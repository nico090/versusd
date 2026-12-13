using System.Collections.Generic;
using Mirror;
using VersusD.Gameplay.Actions;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.GameState;
using UnityEngine;
using UnityEngine.AI;
using Action = VersusD.Gameplay.Actions.Action;
using Random = UnityEngine.Random;

namespace VersusD.Gameplay.Bots
{
    /// <summary>
    /// Server-side "hands" of a bot: it looks around, walks, aims and presses the same buttons a
    /// player presses.
    /// </summary>
    /// <remarks>
    /// <para>Attached at runtime to a bot's avatar by <see cref="ServerBotManager.TryAttachBrain"/>,
    /// so nothing needs to be wired into the player prefab and a human's avatar is untouched.</para>
    ///
    /// <para>Deliberately not built on <see cref="VersusD.Gameplay.GameplayObjects.Character.AI.AIBrain"/>:
    /// that one drives monsters, and its rules are monster rules — it only attacks characters it
    /// "hates", it refuses to consider NPCs as foes at all, and it closes to melee on everything.
    /// A bot has to behave like a hero in a free-for-all: hold a class-appropriate distance, kite,
    /// pick a fight worth having, back off when hurt.</para>
    ///
    /// <para>Every action it takes goes through the <c>Server*</c> entry points on
    /// <see cref="ServerCharacter"/>, which are the exact bodies of the player Commands. That is
    /// what keeps a bot honest: it is frozen at the end of a match like everyone else, it loses
    /// spawn protection the moment it attacks, and it cannot fire an attack that is still on
    /// cooldown.</para>
    /// </remarks>
    public partial class BotBrain : MonoBehaviour
    {
        // How often the bot re-evaluates who to fight. Fast enough to react to someone walking up
        // behind it, slow enough that a dozen bots don't sweep physics every frame.
        const float k_TargetScanInterval = 0.4f;

        // Range of the "who is around me" sweep. Comfortably beyond any hero's attack range so the
        // bot notices a fight before it is already in one.
        const float k_ScanRadius = 22f;

        // Perlin noise drives the aim error, so misses drift in and out like a wobbly hand
        // instead of flickering randomly frame to frame.
        const float k_AimNoiseSpeed = 0.7f;

        // Eye height for line-of-fire checks — waist/chest high, matching ClientInputSender.
        const float k_EyeHeight = 1f;

        // Fallback attack range when an action declares none.
        const float k_DefaultAttackRange = 8f;

        // Seconds of retreat budget regained per second spent not retreating. Below 1 on purpose:
        // room to disengage is something a bot earns by staying in the fight.
        const float k_RetreatBudgetRefillRate = 0.5f;

        // Every brain currently running, so a bot can tell how many of its peers are already on a
        // given foe. Server-only and tiny (a handful of bots), so a linear scan costs nothing.
        static readonly List<BotBrain> s_ActiveBrains = new List<BotBrain>();

        ServerCharacter m_Self;
        BotProfile m_Profile;

        ServerCharacter m_Target;
        float m_NextScanTime;
        float m_EngageAtTime;
        float m_NextSkillTime;
        float m_AimNoiseSeed;

        // Strafe direction (+1/-1) and when to flip it, so the bot circles rather than jittering.
        float m_StrafeSign = 1f;
        float m_NextStrafeFlip;

        // Kiting budget: how much backing away this bot has left in it, and until when it is
        // pinned into standing and fighting. See UpdateRetreatBudget.
        float m_RetreatSecondsLeft;
        float m_HoldGroundUntil;

        // Earliest the basic attack may go out again, which is later than its cooldown.
        float m_NextBasicAttackTime;

        // Engagement rhythm: when this bot started pressing its current target, and until when it
        // is taking a breather. See UpdateEngagementRhythm.
        float m_PressureStartedAt;
        float m_BreatherUntil;

        // Wander state, used when there is nobody to fight.
        Vector3 m_WanderDirection;
        float m_NextWanderChange;
        Vector3 m_LastWanderPosition;
        float m_NextStuckCheck;

        // When a charged attack should be released early, or 0 if it should charge to full.
        float m_ChargeReleaseTime;

        readonly Collider[] m_ScanHits = new Collider[48];
        readonly RaycastHit[] m_LineOfFireHits = new RaycastHit[8];
        LayerMask m_ScanMask;
        LayerMask m_LineOfFireMask;

        void OnEnable() => s_ActiveBrains.Add(this);

        void OnDisable() => s_ActiveBrains.Remove(this);

        public void Initialize(ServerCharacter self, BotProfile profile)
        {
            m_Self = self;
            m_Profile = profile;
            m_AimNoiseSeed = Random.value * 1000f;
            m_ScanMask = LayerMask.GetMask("PCs", "NPCs");
            m_LineOfFireMask = LayerMask.GetMask("Default", "Environment");
            m_NextSkillTime = Time.time + profile.EffectiveSkillIntervalSeconds * Random.Range(0.3f, 1f);
            m_RetreatSecondsLeft = profile.EffectiveRetreatBudgetSeconds;
            m_WanderDirection = Random.insideUnitSphere.WithY(0).normalized;
            m_Greed = Random.Range(k_MinGreed, k_MaxGreed);
        }

        void Update()
        {
            if (m_Self == null || m_Profile == null)
            {
                return;
            }

            // The match is over and the final table is up. Players have their input dropped at the
            // ServerCharacter Commands; a bot must stop asking, or it would spend the endgame
            // walking into a wall.
            if (ServerCharacter.MatchInputFrozen)
            {
                Stop();
                return;
            }

            if (m_Self.LifeState != LifeState.Alive)
            {
                // Dead or downed: no input at all. The respawn is handled by ServerBossRoomState,
                // the same as for a player, and this brain simply picks up again afterwards.
                m_Target = null;
                return;
            }

            // Extraccion: el que ya salio esta fuera del juego, y su personaje solo espera.
            if (m_Self.IsExtracted)
            {
                m_Target = null;
                Stop();
                return;
            }

            bool raiding = UpdateRaid();

            ReleaseChargedAttackIfDue();

            if (Time.time >= m_NextScanTime)
            {
                m_NextScanTime = Time.time + k_TargetScanInterval;
                AcquireTarget();
            }

            if (m_Target == null || !IsViableTarget(m_Target))
            {
                m_Target = null;
                m_PressureStartedAt = 0f;
                m_BreatherUntil = 0f;

                // En una incursion, sin nadie a quien pegarle se va a buscar botin o a la salida
                // en vez de pasear.
                if (raiding && m_HasRaidPoint)
                {
                    MoveToRaidPoint();
                }
                else
                {
                    Wander();
                }

                return;
            }

            UpdateEngagementRhythm();

            // Reaction time: the bot has seen the foe but hasn't acted on it yet. It still walks
            // (it was already walking), it just doesn't shoot — which is what a delay actually
            // looks like on a human.
            bool reacted = Time.time >= m_EngageAtTime;

            AimAtTarget();

            // Yendo a la salida no se queda a pelear: dispara si puede, pero camina hacia afuera.
            // Es lo que hace un humano cargado, y lo que deja que alguien lo persiga.
            // En futbol tampoco: le pega al que tenga cerca, pero sin soltar la pelota.
            if (raiding && m_HasRaidPoint && (m_RaidGoal == BotRaidGoal.Extract || m_Football))
            {
                MoveToRaidPoint(aim: false);
            }
            else
            {
                MoveRelativeToTarget();
            }

            if (!reacted)
            {
                return;
            }

            if (IsTakingBreather)
            {
                // A bot on a breather stays in the fight and keeps circling, it just isn't
                // throwing anything: that pause is the player's turn. Patching itself up is the
                // exception, because backing off to heal is the main reason a player pauses.
                if (m_Self.CharacterClass != null)
                {
                    TryUseSelfSupportSkill(m_Self.CharacterClass);
                }

                return;
            }

            TryAttack();
        }

        // ── Helpers ───────────────────────────────────────────────────────────────────────────

        float HealthFraction()
        {
            int max = m_Self.MaxHitPoints;
            return max > 0 ? Mathf.Clamp01((float)m_Self.HitPoints / max) : 1f;
        }

        /// <summary>How far this bot can actually hit from, based on its basic attack.</summary>
        float AttackRange()
        {
            var skill1 = m_Self.CharacterClass != null ? m_Self.CharacterClass.Skill1 : null;
            float range = skill1 != null ? EffectiveRange(skill1) : 0f;
            return range > 0f ? range : k_DefaultAttackRange;
        }

        /// <summary>
        /// An action's reach. Projectile actions leave <c>Config.Range</c> at zero and carry the
        /// real distance on the projectile, so read that instead — otherwise every ranged bot
        /// would think it had no reach at all and try to walk into melee.
        /// </summary>
        static float EffectiveRange(Action skill)
        {
            if (skill.Config.Range > 0f)
            {
                return skill.Config.Range;
            }

            float best = 0f;
            var projectiles = skill.Config.Projectiles;
            if (projectiles != null)
            {
                foreach (var projectile in projectiles)
                {
                    best = Mathf.Max(best, projectile.Range);
                }
            }

            return best;
        }
    }

    static class BotVectorExtensions
    {
        /// <summary>Flattens a vector onto the ground plane.</summary>
        public static Vector3 WithY(this Vector3 value, float y)
        {
            value.y = y;
            return value;
        }
    }
}
