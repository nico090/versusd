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
    // Atacar: golpe, poderes, fierro y ataques cargados.
    public partial class BotBrain
    {
        // ── Attacking ─────────────────────────────────────────────────────────────────────────

        void TryAttack()
        {
            var characterClass = m_Self.CharacterClass;
            if (characterClass == null)
            {
                return;
            }

            // A support skill on itself (the Mage's self-heal is a friendly Melee) is worth more
            // than any attack when the bot is in trouble.
            if (TryUseSelfSupportSkill(characterClass))
            {
                return;
            }

            float distance = Vector3.Distance(
                m_Self.physicsWrapper.Transform.position,
                m_Target.physicsWrapper.Transform.position);

            // El arma de fuego (solo extraccion) va antes del chequeo de alcance: su gracia es
            // pegar de mas lejos que el ataque del puesto.
            if (TryFireWeapon(distance))
            {
                return;
            }

            // Out of reach: keep walking, don't fire into the floor.
            if (distance > AttackRange() * 1.1f)
            {
                return;
            }

            // Specials come out on their own rhythm; the basic attack fills the gaps.
            if (Time.time >= m_NextSkillTime)
            {
                var special = ChooseSpecialSkill(characterClass, distance);
                if (special != null)
                {
                    m_NextSkillTime = Time.time + m_Profile.EffectiveSkillIntervalSeconds * Random.Range(0.8f, 1.25f);
                    PlaySkill(special, m_Target);
                    return;
                }
            }

            // The basic attack waits out a short hesitation on top of its cooldown. A bot that
            // fires on the exact frame the cooldown ends wins every straight trade by reflex
            // alone, and it is what makes one read as a machine rather than a bad player.
            if (characterClass.Skill1 != null
                && Time.time >= m_NextBasicAttackTime
                && m_Self.ActionPlayer.IsReuseTimeElapsed(characterClass.Skill1.ActionID))
            {
                m_NextBasicAttackTime = Time.time + BotDifficulty.BasicAttackHesitationSeconds();
                PlaySkill(characterClass.Skill1, m_Target);
            }
        }

        /// <summary>
        /// The Mage's Healing Touch and anything else shaped like it: friendly, Melee, cast on
        /// self. Worth using well before the retreat threshold, since healing at 10% HP is already
        /// too late.
        /// </summary>
        bool TryUseSelfSupportSkill(CharacterClass characterClass)
        {
            if (HealthFraction() > Mathf.Max(0.55f, m_Profile.RetreatHealthFraction + 0.2f))
            {
                return false;
            }

            foreach (var skill in new[] { characterClass.Skill2, characterClass.Skill3, characterClass.Skill1 })
            {
                if (skill == null || !skill.Config.IsFriendly || skill.Config.Logic != ActionLogic.Melee)
                {
                    continue;
                }

                if (!m_Self.ActionPlayer.IsReuseTimeElapsed(skill.ActionID))
                {
                    continue;
                }

                var request = new ActionRequestData
                {
                    ActionID = skill.ActionID,
                    ShouldClose = false,
                    CancelMovement = true,
                };
                m_Self.ServerPlayAction(request);
                return true;
            }

            return false;
        }

        /// <summary>Cuando puede volver a usar el arma: a su ritmo, no apenas termina el enfriamiento.</summary>
        float m_NextWeaponTime;

        /// <summary>
        /// Dispara el arma de fuego si tiene una con balas, el objetivo esta a tiro y se lo ve. Con
        /// pausas de un par de segundos: un bot que vacia el cargador de un saque no se lee como
        /// una persona.
        /// </summary>
        bool TryFireWeapon(float distance)
        {
            var weapon = m_Self.Weapon;
            if (weapon == Weapon.None || m_Self.Ammo <= 0 || Time.time < m_NextWeaponTime) return false;
            if (distance > WeaponRules.Range(weapon) * 0.9f) return false;

            var prototype = GameDataSource.Instance.WeaponPrototype(weapon);
            if (prototype == null || !m_Self.ActionPlayer.IsReuseTimeElapsed(prototype.ActionID)) return false;

            if (!ActionUtils.HasLineOfSight(m_Self.physicsWrapper.Transform.position,
                    m_Target.physicsWrapper.Transform.position, out _))
            {
                return false;
            }

            m_NextWeaponTime = Time.time + Random.Range(1.5f, 3.5f);
            PlaySkill(prototype, m_Target);
            return true;
        }

        /// <summary>Picks a ready, in-range offensive special, or null if none apply.</summary>
        Action ChooseSpecialSkill(CharacterClass characterClass, float distance)
        {
            // Skill2 first, then Skill3 — the class's power before its situational trick, which
            // is roughly the order a player reaches for them.
            foreach (var skill in new[] { characterClass.Skill2, characterClass.Skill3 })
            {
                if (skill == null || skill.Config.IsFriendly)
                {
                    continue;
                }

                if (!m_Self.ActionPlayer.IsReuseTimeElapsed(skill.ActionID))
                {
                    continue;
                }

                float range = EffectiveRange(skill);
                if (range > 0f && distance > range)
                {
                    continue;
                }

                return skill;
            }

            return null;
        }

        /// <summary>
        /// Builds and sends the action request. The per-logic field population mirrors
        /// <c>ClientInputSender.PopulateSkillRequest</c> — a projectile needs a Direction, a ground
        /// AoE needs a Position — so a bot's request is indistinguishable from a player's on the
        /// wire and every Action reads the fields it expects.
        /// </summary>
        void PlaySkill(Action skill, ServerCharacter target)
        {
            Vector3 myPosition = m_Self.physicsWrapper.Transform.position;
            Vector3 targetPosition = target.physicsWrapper.Transform.position;

            Vector3 toTarget = targetPosition - myPosition;
            toTarget.y = 0f;
            Vector3 direction = toTarget.sqrMagnitude > 0.0001f
                ? ApplyAimError(toTarget.normalized)
                : m_Self.physicsWrapper.Transform.forward;

            // Aim error has to move the impact point too, or a bot would "miss" with its arrows
            // while its fireballs landed dead centre.
            Vector3 aimedPoint = myPosition + direction * toTarget.magnitude;

            var request = new ActionRequestData
            {
                ActionID = skill.ActionID,
                TargetIds = new[] { target.NetworkObjectId },
                ShouldClose = true,
            };

            switch (skill.Config.Logic)
            {
                case ActionLogic.LaunchProjectile:
                    request.Direction = direction;
                    request.ShouldClose = false;
                    break;
                case ActionLogic.Melee:
                    request.Direction = direction;
                    break;
                case ActionLogic.Target:
                    request.ShouldClose = false;
                    break;
                case ActionLogic.RangedFXTargeted:
                case ActionLogic.DashAttack:
                case ActionLogic.MeteorStrike:
                    request.Position = aimedPoint;
                    request.Direction = direction;
                    break;
                case ActionLogic.Firearm:
                    // Se dispara desde donde esta: nada de acercarse.
                    request.TargetIds = null;
                    request.Direction = direction;
                    request.ShouldClose = false;
                    break;
                case ActionLogic.SpinAttack:
                case ActionLogic.FrostNova:
                    // Centred on the caster — no target, and nothing to chase. Leaving ShouldClose
                    // on would make the bot run at somebody before setting off a burst it was
                    // already standing in the middle of.
                    request.TargetIds = null;
                    request.Direction = direction;
                    request.ShouldClose = false;
                    break;
                default:
                    request.Direction = direction;
                    break;
            }

            m_Self.ServerPlayAction(request);
            HoldGroundAfterAttacking();
            ScheduleChargeRelease(skill);
        }

        /// <summary>
        /// A charged attack (the Archer's charged shot, the Tank's shield) fires by itself once it
        /// reaches full charge. A player often lets go early, though — under pressure, or because
        /// they misjudged it — so a bot whose personality is impatient does too, and takes the
        /// weaker projectile that comes with it.
        /// </summary>
        void ScheduleChargeRelease(Action skill)
        {
            m_ChargeReleaseTime = 0f;

            if (skill.Config.ActionInput == null || m_Profile.ChargeHoldFraction >= 1f)
            {
                return;
            }

            float chargeWindow = skill.Config.ExecTimeSeconds;
            if (chargeWindow <= 0f)
            {
                return;
            }

            m_ChargeReleaseTime = Time.time + chargeWindow * Mathf.Clamp01(m_Profile.ChargeHoldFraction);
        }

        void ReleaseChargedAttackIfDue()
        {
            if (m_ChargeReleaseTime > 0f && Time.time >= m_ChargeReleaseTime)
            {
                m_ChargeReleaseTime = 0f;
                m_Self.ServerStopChargingUp();
            }
        }
    }
}
