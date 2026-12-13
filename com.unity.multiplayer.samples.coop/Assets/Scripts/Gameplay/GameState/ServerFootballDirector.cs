using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.AI;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Server-only: la pelota de la arena. Arma la cancha (dos arcos en las puntas del lado
    /// largo), simula la pelota, la deja patear a cualquiera que la toque y cobra los goles.
    /// </summary>
    /// <remarks>
    /// <para>Un MonoBehaviour suelto creado por <see cref="ServerBossRoomState"/>, como
    /// <see cref="ServerZoneSpawner"/>: lo que se ve viaja por SyncVars de
    /// <see cref="NetworkGameState"/>. Corre en los dos modos.</para>
    ///
    /// <para>Se patea caminando contra la pelota, sin boton nuevo: asi un bot o un patovica la
    /// pueden desviar en medio de una pelea, que es lo que la hace un objeto del mundo y no un
    /// minijuego aparte. Solo los jugadores cobran el gol.</para>
    ///
    /// <para>Las paredes son las del NavMesh: si el paso de la pelota sale de la zona caminable,
    /// rebota con la normal del borde. Es la misma superficie que usan todos, asi que la pelota
    /// nunca queda en un lugar al que nadie puede llegar.</para>
    /// </remarks>
    public class ServerFootballDirector : MonoBehaviour
    {
        NetworkGameState m_GameState;
        Vector3 m_Centre;
        Vector3 m_GoalA;
        Vector3 m_GoalB;

        Vector3 m_Position;
        Vector3 m_Velocity;

        /// <summary>Ultimo jugador que la toco, o ulong.MaxValue si fue un NPC o nadie.</summary>
        ulong m_LastKicker = ulong.MaxValue;

        float m_ResetAt = -1f;

        /// <summary>True si la cancha salio mal armada: la pelota se juega igual, sin goles.</summary>
        bool m_GoalsBroken;

        /// <summary>Hacia donde mira la boca de cada arco.</summary>
        Vector3 m_InwardA, m_InwardB;

        /// <summary>
        /// Si la pelota esta adentro de cada arco porque entro de frente. Solo asi es gol: lo que
        /// se mete por atras o de costado no cuenta (y la red, ademas, no lo deja pasar).
        /// </summary>
        bool m_ThroughMouthA, m_ThroughMouthB;
        readonly Dictionary<uint, float> m_NextKick = new Dictionary<uint, float>();

        /// <summary>La pelota en juego, si hay una (en el servidor).</summary>
        static ServerFootballDirector s_Current;

        /// <summary>Hasta cuando cada proyectil no la vuelve a empujar: uno solo la toca una vez.</summary>
        readonly Dictionary<uint, float> m_ProjectileTouch = new Dictionary<uint, float>();

        public static ServerFootballDirector Create(Transform[] spawnPoints, NetworkGameState gameState)
        {
            var go = new GameObject(nameof(ServerFootballDirector));
            var director = go.AddComponent<ServerFootballDirector>();
            s_Current = director;
            director.m_GameState = gameState;
            director.BuildPitch(spawnPoints);
            return director;
        }

        void BuildPitch(Transform[] spawnPoints)
        {
            // La zona caminable entera: sus esquinas dicen donde esta el lado largo.
            if (!ArenaBuilder.TryGetPlayBounds(out var min, out var max))
            {
                var c = Centroid(spawnPoints);
                min = c - new Vector3(20f, 0f, 20f);
                max = c + new Vector3(20f, 0f, 20f);
            }

            FootballLogic.PlaceGoals(min, max, out var goalA, out var goalB);

            // Todo sobre el NavMesh: el medio de la caja puede caer en un pozo o una columna.
            // Sin fallback al medio para los arcos: un arco encima del medio deja la pelota
            // adentro del gol desde el saque, y se cobra un gol tras otro sin que nadie la toque.
            var centroid = Centroid(spawnPoints);
            m_Centre = Snap((min + max) * 0.5f, centroid);
            m_GoalA = Snap(goalA, goalA);
            m_GoalB = Snap(goalB, goalB);

            float tooClose = FootballRules.GoalRadius * 3f;
            if (FootballLogic.Flat(m_GoalA - m_Centre).magnitude < tooClose
                || FootballLogic.Flat(m_GoalB - m_Centre).magnitude < tooClose)
            {
                Debug.LogError($"[Futbol] Los arcos quedaron encima del medio ({m_GoalA}, {m_GoalB}, medio {m_Centre}): no se cobran goles.");
                m_GoalsBroken = true;
            }

            m_InwardA = FootballLogic.GoalInward(m_GoalA, m_Centre);
            m_InwardB = FootballLogic.GoalInward(m_GoalB, m_Centre);
            m_GameState.SetPitch(m_Centre, m_GoalA, m_GoalB);
            ResetBall();

            Debug.Log($"[Futbol] Cancha armada: medio {m_Centre}, arcos {m_GoalA} y {m_GoalB}.");
        }

        void OnDestroy()
        {
            if (s_Current == this) s_Current = null;
        }

        // ── Poderes contra la pelota ──────────────────────────────────────────────────────────
        // Los llaman las acciones en el servidor. Sin pelota en juego no hacen nada.

        /// <summary>Una explosion: area, meteoro, nova, giro.</summary>
        public static void Blast(Vector3 centre, float radius, ServerCharacter by, float speed = FootballRules.BlastSpeed)
        {
            var ball = s_Current;
            if (ball == null || !ball.Live) return;
            var facing = by != null && by.physicsWrapper != null ? by.physicsWrapper.Transform.forward : Vector3.forward;
            ball.Push(FootballLogic.BlastImpulse(ball.m_Position, centre, radius, speed, facing), by);
        }

        /// <summary>Un tiro o un golpe que va de <paramref name="from"/> a <paramref name="to"/>.</summary>
        public static void Hit(Vector3 from, Vector3 to, float width, ServerCharacter by, float speed = FootballRules.HitSpeed)
        {
            var ball = s_Current;
            if (ball == null || !ball.Live) return;
            ball.Push(FootballLogic.LineImpulse(ball.m_Position, from, to, width, speed), by);
        }

        /// <summary>Un golpe cuerpo a cuerpo: lo que tiene adelante, hasta <paramref name="reach"/>.</summary>
        public static void Swing(ServerCharacter by, float reach)
        {
            if (s_Current == null || by == null || by.physicsWrapper == null) return;
            var t = by.physicsWrapper.Transform;
            Hit(t.position, t.position + t.forward * Mathf.Max(1f, reach + 0.4f), 0.7f, by);
        }

        /// <summary>
        /// Un proyectil en vuelo. Lo llama cada paso; empuja la pelota la primera vez que la toca.
        /// </summary>
        public static void Projectile(uint id, Vector3 from, Vector3 to, float radius, ServerCharacter by)
        {
            var ball = s_Current;
            if (ball == null || !ball.Live) return;
            if (ball.m_ProjectileTouch.TryGetValue(id, out float until) && Time.time < until) return;

            var impulse = FootballLogic.LineImpulse(ball.m_Position, from, to, radius, FootballRules.ProjectileSpeed);
            if (impulse == Vector3.zero) return;
            if (ball.m_ProjectileTouch.Count > 64) ball.m_ProjectileTouch.Clear();
            ball.m_ProjectileTouch[id] = Time.time + 1f;
            ball.Push(impulse, by);
        }

        /// <summary>Si la pelota se puede mover: no durante el festejo de un gol.</summary>
        bool Live => m_GameState != null && m_ResetAt <= 0f && m_GameState.Phase != MatchPhase.Ended;

        void Push(Vector3 impulse, ServerCharacter by)
        {
            if (impulse == Vector3.zero) return;
            m_Velocity = Vector3.ClampMagnitude(FootballLogic.Flat(m_Velocity) * 0.3f + impulse, FootballRules.MaxSpeed);
            if (by != null) m_LastKicker = by.IsNpc ? ulong.MaxValue : by.OwnerClientId;
        }

        void ResetBall()
        {
            m_Position = m_Centre;
            m_Velocity = Vector3.zero;
            m_LastKicker = ulong.MaxValue;
            m_ResetAt = -1f;
            m_ThroughMouthA = m_ThroughMouthB = false;
            m_GameState.SetBall(m_Position, m_Velocity);
        }

        void Update()
        {
            if (m_GameState == null || m_GameState.Phase == MatchPhase.Ended)
            {
                return;
            }

            float dt = Time.deltaTime;

            // Festejo: la pelota se queda en el arco y despues vuelve al medio.
            if (m_ResetAt > 0f)
            {
                if (Time.time >= m_ResetAt) ResetBall();
                return;
            }

            Kicks();
            Move(dt);
            CheckGoals();

            m_GameState.SetBall(m_Position, m_Velocity);
        }

        void Kicks()
        {
            foreach (var identity in NetworkServer.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent(out ServerCharacter character)) continue;
                if (character.LifeState != LifeState.Alive || character.IsExtracted) continue;
                if (character.physicsWrapper == null) continue;

                var feet = character.physicsWrapper.Transform.position;
                if (!FootballLogic.InReach(m_Position, feet)) continue;

                uint id = identity.netId;
                if (m_NextKick.TryGetValue(id, out float next) && Time.time < next) continue;
                m_NextKick[id] = Time.time + FootballRules.KickCooldown;

                m_Velocity = FootballLogic.Kick(m_Position, feet, m_Velocity);
                m_LastKicker = character.IsNpc ? ulong.MaxValue : character.OwnerClientId;
            }
        }

        void Move(float dt)
        {
            if (m_Velocity == Vector3.zero) return;

            var from = m_Position;
            var to = from;
            var velocity = m_Velocity;
            FootballLogic.Step(ref to, ref velocity, dt);

            // Los arcos son solidos: palos, costados y fondo de la red. Solo la boca esta abierta.
            if (!m_GoalsBroken)
            {
                if (FootballLogic.HitsGoalFrame(from, to, m_GoalA, m_InwardA, out var frameNormal)
                    || FootballLogic.HitsGoalFrame(from, to, m_GoalB, m_InwardB, out frameNormal))
                {
                    m_Velocity = FootballLogic.Bounce(velocity, frameNormal);
                    return;
                }

                Track(ref m_ThroughMouthA, from, to, m_GoalA, m_InwardA);
                Track(ref m_ThroughMouthB, from, to, m_GoalB, m_InwardB);
            }

            if (NavMesh.Raycast(from, to, out var hit, NavMesh.AllAreas))
            {
                // Contra el borde: se queda donde pego, un poco para adentro, y rebota.
                var normal = FootballLogic.Flat(hit.normal);
                m_Position = hit.position + normal.normalized * 0.05f;
                m_Velocity = FootballLogic.Bounce(velocity, normal);
                return;
            }

            // Pegada al piso: el NavMesh sube y baja con las rampas.
            if (NavMesh.SamplePosition(to, out var floor, 1.5f, NavMesh.AllAreas))
            {
                to.y = floor.position.y;
            }

            m_Position = to;
            m_Velocity = velocity;
        }

        /// <summary>
        /// Anota si la pelota entro a un arco por la boca, y lo olvida cuando vuelve a la cancha.
        /// </summary>
        static void Track(ref bool throughMouth, Vector3 from, Vector3 to, Vector3 goal, Vector3 inward)
        {
            if (FootballLogic.CrossesMouth(from, to, goal, inward)) throughMouth = true;
            else if (FootballLogic.GoalLocal(to, goal, inward).y <= 0f) throughMouth = false;
        }

        void CheckGoals()
        {
            if (m_GoalsBroken) return;

            // Gol es la pelota entera pasada la linea, habiendo entrado de frente.
            bool intoA = m_ThroughMouthA && FootballLogic.FullyIn(m_Position, m_GoalA, m_InwardA);
            bool goal = intoA || (m_ThroughMouthB && FootballLogic.FullyIn(m_Position, m_GoalB, m_InwardB));
            if (!goal) return;

            m_Velocity = Vector3.zero;
            m_ResetAt = Time.time + FootballRules.ResetDelay;

            // En el calentamiento el gol se festeja pero no se cobra: nada de lo que pase ahi cuenta.
            bool counts = m_GameState.Phase == MatchPhase.Normal || m_GameState.Phase == MatchPhase.DoubleKills;

            // Por equipos el gol es del equipo que ataca ese arco, lo haya tocado ultimo quien lo
            // haya tocado: un rebote en un referi o un gol en contra tambien cuentan.
            // En la extraccion los equipos juntan guita, no goles: la pelota sigue pagando al
            // que la mete, como antes.
            if (m_GameState.IsTeamMode && m_GameState.IsFootball)
            {
                if (!counts) return;
                byte team = FootballTeams.ScorerOf(intoA);
                m_GameState.AwardTeamGoal(team, m_LastKicker);
                Debug.Log($"[Futbol] Gol del equipo {team} (ultimo toque {m_LastKicker}).");
                return;
            }

            if (counts && m_LastKicker != ulong.MaxValue)
            {
                m_GameState.AwardGoal(m_LastKicker);
                Debug.Log($"[Futbol] Gol de {m_LastKicker}.");
            }
        }

        static Vector3 Snap(Vector3 point, Vector3 fallback)
        {
            if (NavMesh.SamplePosition(point, out var hit, 8f, NavMesh.AllAreas)) return hit.position;
            if (NavMesh.SamplePosition(fallback, out hit, 8f, NavMesh.AllAreas)) return hit.position;
            return fallback;
        }

        static Vector3 Centroid(Transform[] points)
        {
            var sum = Vector3.zero;
            int counted = 0;
            if (points != null)
            {
                foreach (var p in points)
                {
                    if (p == null) continue;
                    sum += p.position;
                    counted++;
                }
            }

            return counted == 0 ? Vector3.zero : sum / counted;
        }
    }
}
