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
    // Ritmo de pelea, eleccion de objetivo y punteria.
    public partial class BotBrain
    {
        // ── Engagement rhythm ─────────────────────────────────────────────────────────────────

        /// <summary>True while the bot is between bursts of aggression.</summary>
        bool IsTakingBreather => Time.time < m_BreatherUntil;

        /// <summary>
        /// Runs the press/rest clock: after <see cref="BotProfile.PressureSeconds"/> of unbroken
        /// aggression the bot backs off and stops attacking for
        /// <see cref="BotProfile.BreatherSeconds"/>, then starts a fresh stint.
        /// </summary>
        /// <remarks>
        /// Nothing else in here ever makes a bot stop coming at you. It closes to its preferred
        /// range and attacks whenever it can, which one-on-one is merely hard, but three of them
        /// doing it at once leaves no moment in the fight that belongs to the player. Players
        /// break off constantly — to reposition, to wait out a cooldown, because they lost their
        /// nerve — and this is the cheapest way to give a bot the same shape.
        /// </remarks>
        void UpdateEngagementRhythm()
        {
            float now = Time.time;

            if (now < m_BreatherUntil)
            {
                return;
            }

            if (m_BreatherUntil > 0f)
            {
                // Rested: start the next stint from here.
                m_BreatherUntil = 0f;
                m_PressureStartedAt = now;
                return;
            }

            if (m_PressureStartedAt <= 0f)
            {
                m_PressureStartedAt = now;
                return;
            }

            if (now - m_PressureStartedAt >= m_Profile.EffectivePressureSeconds)
            {
                m_BreatherUntil = now + m_Profile.EffectiveBreatherSeconds;
            }
        }

        // ── Target selection ──────────────────────────────────────────────────────────────────

        /// <summary>
        /// Picks the fight worth having. Scored in metres so every preference is expressed as
        /// "this foe feels N metres closer", which keeps distance, target type and the bot's taste
        /// for finishing off the wounded on one comparable scale.
        /// </summary>
        void AcquireTarget()
        {
            Vector3 myPosition = m_Self.physicsWrapper.Transform.position;
            int hitCount = Physics.OverlapSphereNonAlloc(myPosition, k_ScanRadius, m_ScanHits, m_ScanMask);

            ServerCharacter best = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                var candidate = m_ScanHits[i].GetComponentInParent<ServerCharacter>();
                if (!IsViableTarget(candidate))
                {
                    continue;
                }

                Vector3 candidatePosition = candidate.physicsWrapper.Transform.position;
                float score = BotTargetScoring.Score(
                    Vector3.Distance(myPosition, candidatePosition),
                    candidate.IsNpc,
                    BotTargetScoring.HealthFraction(candidate.HitPoints, candidate.MaxHitPoints),
                    CountBotsTargeting(candidate),
                    m_Profile.NpcInterest,
                    m_Profile.WoundedTargetBias);

                // Don't commit to someone on the far side of a wall.
                if (!HasLineOfFire(myPosition, candidatePosition))
                {
                    continue;
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            if (best != m_Target)
            {
                m_Target = best;
                m_EngageAtTime = Time.time + m_Profile.EffectiveReactionSeconds;
                // A new fight starts a fresh stint, so switching targets can't be used to dodge
                // the breather — nor does it carry an old one over onto somebody new.
                m_PressureStartedAt = 0f;
                m_BreatherUntil = 0f;
            }
        }

        /// <summary>How many other bots are already fighting <paramref name="candidate"/>.</summary>
        int CountBotsTargeting(ServerCharacter candidate)
        {
            int count = 0;
            for (int i = 0; i < s_ActiveBrains.Count; i++)
            {
                var brain = s_ActiveBrains[i];
                if (brain != this && brain.m_Target == candidate)
                {
                    count++;
                }
            }

            return count;
        }

        bool IsViableTarget(ServerCharacter candidate)
        {
            return candidate != null
                   && candidate != m_Self
                   && candidate.LifeState == LifeState.Alive
                   && !candidate.IsStealthy
                   // Extraccion: el que salio sigue en el mundo, invisible y sin colision.
                   && !candidate.IsExtracted
                   && candidate.physicsWrapper != null
                   // Por equipos, al compañero no se le pega (tampoco le haria daño).
                   && !(s_GameState != null && s_GameState.AreTeammates(m_Self, candidate));
        }

        bool HasLineOfFire(Vector3 from, Vector3 to)
        {
            Vector3 eye = from + Vector3.up * k_EyeHeight;
            Vector3 targetEye = to + Vector3.up * k_EyeHeight;
            Vector3 delta = targetEye - eye;
            float distance = delta.magnitude;
            if (distance < 0.01f)
            {
                return true;
            }

            int hitCount = Physics.RaycastNonAlloc(new Ray(eye, delta / distance), m_LineOfFireHits,
                distance, m_LineOfFireMask, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                // Bodies are not cover — same rule as the player's aim assist, and for the same
                // reason: a plain raycast ends inside the target and would always report a wall.
                if (m_LineOfFireHits[i].transform.GetComponentInParent<ServerCharacter>() != null)
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        // ── Aiming ────────────────────────────────────────────────────────────────────────────

        void AimAtTarget()
        {
            Vector3 toTarget = m_Target.physicsWrapper.Transform.position - m_Self.physicsWrapper.Transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.0001f)
            {
                return;
            }

            m_Self.ServerSetAimDirection(ApplyAimError(toTarget.normalized));
        }

        /// <summary>
        /// Swings the aim off-target by a slowly wandering amount. A bot whose aim is exact reads
        /// as a machine even when everything else about it is human; a bot whose aim jitters
        /// randomly reads as broken. Perlin noise gives it a hand that drifts.
        /// </summary>
        Vector3 ApplyAimError(Vector3 direction)
        {
            float error = m_Profile.EffectiveAimErrorDegrees;
            if (error <= 0.01f)
            {
                return direction;
            }

            float noise = Mathf.PerlinNoise(m_AimNoiseSeed, Time.time * k_AimNoiseSpeed) * 2f - 1f;
            return Quaternion.Euler(0f, noise * error, 0f) * direction;
        }
    }
}
