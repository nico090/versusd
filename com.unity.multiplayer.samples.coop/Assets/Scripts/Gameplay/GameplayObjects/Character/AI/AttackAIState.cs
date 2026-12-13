using System;
using System.Collections.Generic;
using VersusD.Gameplay.Actions;
using UnityEngine;
using Action = VersusD.Gameplay.Actions.Action;
using Random = UnityEngine.Random;

namespace VersusD.Gameplay.GameplayObjects.Character.AI
{
    public class AttackAIState : AIState
    {
        private AIBrain m_Brain;
        private ServerActionPlayer m_ServerActionPlayer;
        private ServerCharacter m_Foe;
        private Action m_CurAttackAction;

        List<Action> m_AttackActions;

        public AttackAIState(AIBrain brain, ServerActionPlayer serverActionPlayer)
        {
            m_Brain = brain;
            m_ServerActionPlayer = serverActionPlayer;
        }

        public override bool IsEligible()
        {
            return m_Foe != null || ChooseFoe() != null;
        }

        public override void Initialize()
        {
            m_AttackActions = new List<Action>();
            if (m_Brain.CharacterData.Skill1 != null)
            {
                m_AttackActions.Add(m_Brain.CharacterData.Skill1);
            }
            if (m_Brain.CharacterData.Skill2 != null)
            {
                m_AttackActions.Add(m_Brain.CharacterData.Skill2);
            }
            if (m_Brain.CharacterData.Skill3 != null)
            {
                m_AttackActions.Add(m_Brain.CharacterData.Skill3);
            }

            // pick a starting attack action from the possible
            m_CurAttackAction = m_AttackActions[Random.Range(0, m_AttackActions.Count)];

            // clear any old foe info; we'll choose a new one in Update()
            m_Foe = null;
        }

        public override void Update()
        {
            if (!m_Brain.IsAppropriateFoe(m_Foe))
            {
                // time for a new foe!
                m_Foe = ChooseFoe();
                // whatever we used to be doing, stop that. New plan is coming!
                m_ServerActionPlayer.ClearActions(true);
            }

            // if we're out of foes, stop! IsEligible() will now return false so we'll soon switch to a new state
            if (!m_Foe)
            {
                return;
            }

            // El policia armado: si lo tiene a tiro y sin pared en el medio, se planta y dispara.
            if (TryShoot()) return;

            // see if we're already chasing or attacking our active foe!
            if (m_ServerActionPlayer.GetActiveActionInfo(out var info))
            {
                if (GameDataSource.Instance.GetActionPrototypeByID(info.ActionID).IsChaseAction)
                {
                    if (info.TargetIds != null && info.TargetIds[0] == m_Foe.NetworkObjectId)
                    {
                        // yep we're chasing our foe; all set! (The attack is enqueued after it)
                        return;
                    }
                }
                else if (info.ActionID == m_CurAttackAction.ActionID)
                {
                    if (info.TargetIds != null && info.TargetIds[0] == m_Foe.NetworkObjectId)
                    {
                        // yep we're attacking our foe; all set!
                        return;
                    }
                }
                else if (GameDataSource.Instance.GetActionPrototypeByID(info.ActionID).IsStunAction)
                {
                    // we can't do anything right now. We're stunned!
                    return;
                }
            }

            // choose the attack to use
            m_CurAttackAction = ChooseAttack();
            if (m_CurAttackAction == null)
            {
                // no actions are usable right now
                return;
            }

            // attack!
            var attackData = new ActionRequestData
            {
                ActionID = m_CurAttackAction.ActionID,
                TargetIds = new ulong[] { m_Foe.NetworkObjectId },
                ShouldClose = true,
                Direction = m_Brain.GetMyServerCharacter().physicsWrapper.Transform.forward
            };
            float distToFoe = Vector3.Distance(
                m_Brain.GetMyServerCharacter().physicsWrapper.Transform.position,
                m_Foe.physicsWrapper.Transform.position);
            Debug.Log($"[AttackDebug] {m_Brain.GetMyServerCharacter().name} issuing attack '{m_CurAttackAction.name}' at foe {m_Foe.NetworkObjectId} (dist={distToFoe:F2}, attackRange={m_CurAttackAction.Config.Range})");
            m_ServerActionPlayer.PlayAction(ref attackData);
        }

        /// <summary>
        /// Picks the most appropriate foe for us to attack right now, or null if none are appropriate
        /// (Currently just chooses the foe closest to us in distance)
        /// </summary>
        /// <returns></returns>
        /// <summary>
        /// True si este turno lo decide el arma (disparo, o esperar el proximo tiro a tiro).
        /// False si no tiene arma o el enemigo esta lejos o tapado: ahi lo persigue como siempre.
        /// </summary>
        float m_NextShot;

        bool TryShoot()
        {
            var me = m_Brain.GetMyServerCharacter();
            if (me.Weapon == Configuration.Weapon.None) return false;
            var firearm = GameDataSource.Instance.WeaponPrototype(me.Weapon);
            if (firearm == null) return false;

            Vector3 from = me.physicsWrapper.Transform.position + Vector3.up * FirearmAction.MuzzleHeight;
            Vector3 to = m_Foe.physicsWrapper.Transform.position + Vector3.up * 1f;
            float range = Configuration.WeaponRules.Range(me.Weapon) * Configuration.NpcBalance.ShooterRangeFraction;
            if ((to - from).sqrMagnitude > range * range) return false;
            if (Physics.Linecast(from, to, LayerMask.GetMask("Environment"), QueryTriggerInteraction.Ignore)) return false;

            // A tiro: no se acerca mas. Si el arma no esta lista, espera quieto.
            if (m_ServerActionPlayer.GetActiveActionInfo(out var info)
                && GameDataSource.Instance.GetActionPrototypeByID(info.ActionID).IsChaseAction)
            {
                m_ServerActionPlayer.ClearActions(false);
            }

            if (!m_ServerActionPlayer.IsReuseTimeElapsed(firearm.ActionID) || Time.time < m_NextShot) return true;
            m_NextShot = Time.time + firearm.Config.ReuseTimeSeconds * Configuration.NpcBalance.ShooterCadenceFactor
                         + Random.Range(0f, 0.6f);

            float spread = Configuration.NpcBalance.ShooterSpreadDegrees;
            var dir = Quaternion.Euler(Random.Range(-spread, spread) * 0.4f, Random.Range(-spread, spread), 0f) * (to - from).normalized;
            var shot = new ActionRequestData
            {
                ActionID = firearm.ActionID,
                Direction = dir,
                ShouldClose = false,
                ShouldQueue = false,
            };
            m_ServerActionPlayer.PlayAction(ref shot);
            return true;
        }

        private ServerCharacter ChooseFoe()
        {
            Vector3 myPosition = m_Brain.GetMyServerCharacter().physicsWrapper.Transform.position;

            float closestDistanceSqr = int.MaxValue;
            ServerCharacter closestFoe = null;
            foreach (var foe in m_Brain.GetHatedEnemies())
            {
                float distanceSqr = (myPosition - foe.physicsWrapper.Transform.position).sqrMagnitude;
                if (distanceSqr < closestDistanceSqr)
                {
                    closestDistanceSqr = distanceSqr;
                    closestFoe = foe;
                }
            }
            return closestFoe;
        }

        /// <summary>
        /// Randomly picks a usable attack. If no actions are usable right now, returns null.
        /// </summary>
        /// <returns>Action to attack with, or null</returns>
        private Action ChooseAttack()
        {
            // make a random choice
            int idx = Random.Range(0, m_AttackActions.Count);

            // now iterate through our options to find one that's currently usable
            bool anyUsable;
            do
            {
                anyUsable = false;
                foreach (var attack in m_AttackActions)
                {
                    if (m_ServerActionPlayer.IsReuseTimeElapsed(attack.ActionID))
                    {
                        anyUsable = true;
                        if (idx == 0)
                        {
                            return attack;
                        }
                        --idx;
                    }
                }
            } while (anyUsable);

            // none of our actions are available now
            return null;
        }
    }
}
