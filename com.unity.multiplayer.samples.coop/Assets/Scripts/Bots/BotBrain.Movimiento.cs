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
    // Moverse alrededor del objetivo, retirarse, deambular y frenar.
    public partial class BotBrain
    {
        // ── Movement ──────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Holds the distance the personality wants to fight at: close it, back off it, or circle
        /// on it. This is the main thing that makes a Brawler and a Sniper read as different
        /// players rather than the same bot with different numbers.
        /// </summary>
        void MoveRelativeToTarget()
        {
            Vector3 myPosition = m_Self.physicsWrapper.Transform.position;
            Vector3 toTarget = m_Target.physicsWrapper.Transform.position - myPosition;
            toTarget.y = 0f;

            float distance = toTarget.magnitude;
            if (distance < 0.01f)
            {
                Stop();
                return;
            }

            Vector3 forward = toTarget / distance;
            Vector3 strafe = Vector3.Cross(Vector3.up, forward) * CurrentStrafeSign();

            float preferredDistance = Mathf.Max(1.5f, AttackRange() * m_Profile.PreferredRangeFactor);
            bool hurt = HealthFraction() < m_Profile.RetreatHealthFraction;
            bool crowded = distance < preferredDistance * 0.75f;

            // Charged against the budget here rather than inside the branch: the bot is trying to
            // back off for as long as it wants space, whether or not it gets to this frame.
            bool mayGiveGround = UpdateRetreatBudget(crowded && !hurt);

            Vector3 desired;
            if (IsTakingBreather)
            {
                // Resetting the fight rather than leaving it: gives ground only while the foe is
                // inside the range it wants, otherwise just circles. It isn't attacking during
                // this window, so backing off here reads as a pause, not as running away.
                desired = (crowded ? -forward * 0.55f : forward * 0.1f)
                          + strafe * Mathf.Max(0.6f, m_Profile.StrafeAmount);
            }
            else if (hurt)
            {
                // Break off. Still circling, so it retreats around cover rather than backing into
                // a corner in a straight line. A real escape at low HP is not budgeted — a player
                // runs too, and RetreatHealthFraction already makes it rare.
                desired = -forward * 0.8f + strafe * 0.6f;
            }
            else if (distance > preferredDistance * 1.15f)
            {
                // Acercandose: por el camino, asi rodea un contenedor en vez de empujarlo.
                // Con vista despejada SteerTowards devuelve el mismo "forward".
                desired = SteerTowards(myPosition, m_Target.physicsWrapper.Transform.position)
                          * Mathf.Lerp(0.6f, 1f, m_Profile.Aggression)
                          + strafe * m_Profile.StrafeAmount * 0.5f;
            }
            else if (crowded && mayGiveGround)
            {
                desired = -forward * 0.7f + strafe * m_Profile.StrafeAmount;
            }
            else if (crowded)
            {
                // Out of room to give: stand and trade. It keeps circling, because a bot planted
                // dead still reads as one that has frozen, but it stops walking away — which is
                // the entire point of the budget.
                desired = strafe * Mathf.Max(0.5f, m_Profile.StrafeAmount) + forward * 0.15f;
            }
            else
            {
                // At the range it wants: circle, and drift in or out a little so two bots at the
                // same preferred range don't lock into a static stand-off.
                desired = strafe * Mathf.Max(0.4f, m_Profile.StrafeAmount)
                          + forward * Random.Range(-0.15f, 0.15f);
            }

            desired.y = 0f;
            if (desired.sqrMagnitude < 0.0001f)
            {
                Stop();
                return;
            }

            m_Self.ServerSetMovementDirection(desired.normalized);
        }

        /// <summary>
        /// Runs the kiting budget and answers whether the bot may give ground this frame.
        /// </summary>
        /// <remarks>
        /// <para>A retreating bot moves at exactly the player's speed, so unlimited kiting is not
        /// a difficulty setting — it is an unbeatable one. Without this the loop was: attack,
        /// walk backwards for the whole cooldown, attack again the frame it is up. The budget
        /// drains while the bot wants space and trickles back while it doesn't, and running it dry
        /// pins the bot into <see cref="BotProfile.HoldGroundSeconds"/> of standing and trading —
        /// which is the window a player needs to actually land something.</para>
        ///
        /// <para>Surviving that window refills the budget: holding its ground is what earns a bot
        /// the right to disengage again, so the behaviour cycles instead of latching off.</para>
        /// </remarks>
        bool UpdateRetreatBudget(bool wantsSpace)
        {
            float now = Time.time;

            if (m_HoldGroundUntil > 0f)
            {
                if (now < m_HoldGroundUntil)
                {
                    return false;
                }

                m_HoldGroundUntil = 0f;
                m_RetreatSecondsLeft = m_Profile.EffectiveRetreatBudgetSeconds;
            }

            if (!wantsSpace)
            {
                m_RetreatSecondsLeft = Mathf.Min(
                    m_Profile.EffectiveRetreatBudgetSeconds,
                    m_RetreatSecondsLeft + Time.deltaTime * k_RetreatBudgetRefillRate);
                return true;
            }

            m_RetreatSecondsLeft -= Time.deltaTime;
            if (m_RetreatSecondsLeft > 0f)
            {
                return true;
            }

            m_RetreatSecondsLeft = 0f;
            m_HoldGroundUntil = now + m_Profile.EffectiveHoldGroundSeconds;
            return false;
        }

        /// <summary>
        /// Follow-through: having committed to an attack, the bot stays in it for a beat instead
        /// of stepping back on the same frame it swings.
        /// </summary>
        void HoldGroundAfterAttacking()
        {
            m_HoldGroundUntil = Mathf.Max(m_HoldGroundUntil, Time.time + m_Profile.EffectiveFollowThroughSeconds);
        }

        float CurrentStrafeSign()
        {
            if (Time.time >= m_NextStrafeFlip)
            {
                m_NextStrafeFlip = Time.time + Random.Range(1.2f, 3.5f);
                // A bot that always circles the same way is a tell; flipping at random intervals
                // is what makes the movement read as a person changing their mind.
                m_StrafeSign = Random.value < 0.5f ? -1f : 1f;
            }

            return m_StrafeSign;
        }

        /// <summary>
        /// No target: roam. Bots that stand still in a corner are the clearest possible giveaway,
        /// and roaming is also what puts them where the fighting is.
        /// </summary>
        void Wander()
        {
            Vector3 position = m_Self.physicsWrapper.Transform.position;

            if (Time.time >= m_NextWanderChange)
            {
                m_NextWanderChange = Time.time + Random.Range(2f, 4.5f);
                m_WanderDirection = Random.insideUnitSphere.WithY(0f).normalized;
            }

            // Walked into a wall: the NavMeshAgent slides but the bot would keep pushing forever.
            // If it has barely moved since the last check, pick somewhere else to go.
            if (Time.time >= m_NextStuckCheck)
            {
                m_NextStuckCheck = Time.time + 1f;
                if ((position - m_LastWanderPosition).sqrMagnitude < 0.25f)
                {
                    m_WanderDirection = Quaternion.Euler(0f, Random.Range(100f, 260f), 0f) * m_WanderDirection;
                    m_NextWanderChange = Time.time + Random.Range(2f, 4.5f);
                }

                m_LastWanderPosition = position;
            }

            m_Self.ServerSetMovementDirection(m_WanderDirection);
            m_Self.ServerSetAimDirection(m_WanderDirection);
        }

        void Stop()
        {
            m_Self.ServerSetMovementDirection(Vector3.zero);
        }
    }
}
