using System;
using System.Collections;
using Mirror;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Actions;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects.Character.AI;
using Unity.Multiplayer.Samples.BossRoom;
using UnityEngine;
using UnityEngine.Serialization;
using Action = VersusD.Gameplay.Actions.Action;

namespace VersusD.Gameplay.GameplayObjects.Character
{
    // Vida, dano, caida al vacio, muerte y revivir.
    public partial class ServerCharacter
    {
        void InitializeHitPoints()
        {
            HitPoints = MaxHitPoints;

            if (!IsNpc)
            {
                SessionPlayerData? sessionPlayerData = SessionManager<SessionPlayerData>.Instance.GetPlayerData((ulong)(uint)(connectionToClient?.connectionId ?? 0));
                if (sessionPlayerData is { HasCharacterSpawned: true })
                {
                    HitPoints = sessionPlayerData.Value.CurrentHitPoints;
                    if (HitPoints <= 0)
                    {
                        LifeState = LifeState.Fainted;
                    }
                }
            }
        }

        void OnLifeStateChanged(LifeState prevLifeState, LifeState lifeState)
        {
            if (lifeState != LifeState.Alive)
            {
                m_ServerActionPlayer.ClearActions(true);
                m_Movement.CancelMove();
            }
        }

        IEnumerator KilledDestroyProcess(float delaySeconds)
        {
            yield return new WaitForSeconds(delaySeconds);

            if (gameObject != null)
            {
                NetworkServer.Destroy(gameObject);
            }
        }

        /// <summary>
        /// Directly apply an HP change to this character, routed through the normal
        /// healing/damage pipeline (respects the alive-check, healing buffs, clamping, etc.).
        /// Used by self-targeted actions such as the Mage's self-heal, which don't go through
        /// the usual foe-detection path. Positive = heal, negative = damage.
        /// </summary>
        public void ApplyHealthChange(ServerCharacter inflicter, int hitPoints)
        {
            m_DamageReceiver.ReceiveHitPoints(inflicter, hitPoints);
        }

        /// <summary>
        /// Receive an HP change from somewhere. Could be healing or damage.
        /// </summary>
        /// <param name="inflicter">Person dishing out this damage/healing. Can be null. </param>
        /// <param name="HP">The HP to receive. Positive value is healing. Negative is damage.  </param>
        void ReceiveHP(ServerCharacter inflicter, int HP)
        {
            // Alguien que ya salio de la cancha no recibe nada: ni daño ni curacion.
            if (m_Extracted)
            {
                return;
            }

            //to our own effects, and modify the damage or healing as appropriate. But in this game, we just take it straight.
            if (HP > 0)
            {
                m_ServerActionPlayer.OnGameplayActivity(Action.GameplayActivity.Healed);
                float healingMod = m_ServerActionPlayer.GetBuffedValue(Action.BuffableValue.PercentHealingReceived);
                HP = (int)(HP * healingMod);
            }
            else
            {
                // Nobody can be hurt during the warm-up. Checked here, at the one point every
                // source of damage funnels through, so it covers players, imps, hazard zones and
                // anything added later without each of them having to know about the phase.
                if (MatchWarmup && !IsNpc)
                {
                    return;
                }

                // Por equipos no hay fuego amigo. Aca, por la misma razon que el calentamiento:
                // cubre cuerpo a cuerpo, area, proyectiles y meteoro sin tocar cada accion.
                if (inflicter != null && inflicter != this && AreTeammates != null && AreTeammates(inflicter, this))
                {
                    return;
                }

                // Spawn protection / brief immunity. Unconditional (unlike the god-mode
                // check below, which the release dedicated-server build compiles out), so
                // post-respawn invulnerability actually works on the headless server.
                if (Time.time < m_InvulnerableUntilTime)
                {
                    return;
                }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                // Don't apply damage if god mode is on
                if (NetLifeState.IsGodMode)
                {
                    return;
                }
#endif

                // Monsters hit harder than their Action .assets say. Scaling here (the single
                // choke point every melee/projectile/AOE/trample hit passes through) buffs every
                // NPC attack at once, instead of having to touch each action asset.
                // int.MinValue is used by the debug "kill" cheat; leave those alone so negating
                // it can't overflow.
                if (inflicter != null && inflicter.IsNpc && HP > int.MinValue / 4)
                {
                    HP = -NpcBalance.ScaleDamage(-HP, inflicter.CharacterType);
                }

                m_ServerActionPlayer.OnGameplayActivity(Action.GameplayActivity.AttackedByEnemy);
                float damageMod = m_ServerActionPlayer.GetBuffedValue(Action.BuffableValue.PercentDamageReceived);
                HP = (int)(HP * damageMod);

                serverAnimationHandler.SetTrigger("HitReact1");
            }

            // The violet zone, applied to the ATTACKER's buff and only to damage. Done here, at
            // the single point every source of damage passes through, rather than in the actions:
            // there are a dozen of those and any new one would silently miss the buff. Healing is
            // left alone — a damage boon that also doubled the Mage's heal would be a different
            // power entirely.
            if (HP < 0 && inflicter != null && ZoneBoons.HasDamage((uint)inflicter.netId))
            {
                HP = Mathf.RoundToInt(HP * ZoneRules.DamageMultiplier);
            }

            // La manopla del bolso de extraccion, por el mismo embudo y por la misma razon.
            if (HP < 0 && inflicter != null && inflicter.Loadout != LoadoutItems.None)
            {
                HP = Mathf.RoundToInt(HP * LoadoutRules.DamageMultiplier(inflicter.Loadout));
            }

            // La campera del que recibe, tambien por el embudo. Neutra fuera de la extraccion.
            if (HP < 0 && HP > int.MinValue / 4 && !IsNpc)
            {
                HP = Mathf.RoundToInt(HP * WardrobeBonus.DamageTaken);
            }

            // Clamp against MaxHitPoints, not the raw BaseHP asset value: both NpcBalance (monster
            // HP pools) and HeroBalance (the PvP hero pass) move the real ceiling away from BaseHP,
            // and healing past it would hand back HP a class is not supposed to have.
            HitPoints = Mathf.Clamp(HitPoints + HP, 0, MaxHitPoints);

            // La marca de impacto en la mira del que pego. Solo a jugadores: a los monstruos no
            // les sirve, y el embudo es el mismo para golpes, proyectiles, zonas y armas.
            if (HP < 0 && inflicter != null && inflicter != this && !inflicter.IsNpc)
            {
                inflicter.TargetHitConfirmed(HitPoints <= 0);
            }

            if (m_AIBrain != null)
            {
                //let the brain know about the modified amount of damage we received.
                m_AIBrain.ReceiveHP(inflicter, HP);
            }

            //we can't currently heal a dead character back to Alive state.
            //that's handled by a separate function.
            if (HitPoints <= 0)
            {
                Die(inflicter);
            }
        }

        /// <summary>
        /// Server: se cayo del escenario y muere ya, sin pasar por el embudo de daño: ni el
        /// calentamiento ni la proteccion de respawn lo salvan, porque no hay forma de volver.
        /// Nadie se lleva los puntos.
        /// </summary>
        void CheckFall()
        {
            if (LifeState != LifeState.Alive || m_Extracted) return;
            if (!DeathmatchRules.FellOff(transform.position.y, m_SpawnY)) return;
            HitPoints = 0;
            Die(null);
        }

        void Die(ServerCharacter inflicter)
        {
            {
                m_LastLethalInflicter = inflicter;

                if (IsNpc)
                {
                    // Through NpcBalance, which overrides the boss's prefab value of -1 — the
                    // sentinel that was stopping its body from ever being despawned.
                    float destroyDelay = NpcBalance.GetKilledDestroyDelay(CharacterType, m_KilledDestroyDelaySeconds);
                    if (destroyDelay >= 0.0f && LifeState != LifeState.Dead)
                    {
                        StartCoroutine(KilledDestroyProcess(destroyDelay));
                    }

                    LifeState = LifeState.Dead;
                }
                else
                {
                    LifeState = LifeState.Fainted;
                }

                m_ServerActionPlayer.ClearActions(false);
            }
        }

        /// <summary>
        /// Determines a gameplay variable for this character. The value is determined
        /// by the character's active Actions.
        /// </summary>
        /// <param name="buffType"></param>
        /// <returns></returns>
        public float GetBuffedValue(Action.BuffableValue buffType)
        {
            return m_ServerActionPlayer.GetBuffedValue(buffType);
        }

        /// <summary>
        /// Receive a Life State change that brings Fainted characters back to Alive state.
        /// </summary>
        /// <param name="inflicter">Person reviving the character.</param>
        /// <param name="HP">The HP to set to a newly revived character.</param>
        public void Revive(ServerCharacter inflicter, int HP)
        {
            if (LifeState == LifeState.Fainted)
            {
                HitPoints = Mathf.Clamp(HP, 0, MaxHitPoints);
                NetLifeState.LifeState = LifeState.Alive;
            }
        }
    }
}
