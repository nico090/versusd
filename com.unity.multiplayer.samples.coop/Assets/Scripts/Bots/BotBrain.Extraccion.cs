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
    // Extraccion y futbol: buscar botin, salir y seguir el NavMesh.
    public partial class BotBrain
    {
        // ── Extraccion ────────────────────────────────────────────────────────────────────────

        /// <summary>Cada cuanto el bot repiensa que hacer en la incursion.</summary>
        const float k_RaidThinkInterval = 0.5f;

        /// <summary>Hasta donde mira para elegir una pila. Mas lejos, pasea y se la cruza.</summary>
        const float k_LootSearchRadius = 45f;

        /// <summary>Rango de codicia: cuanto junta cada bot antes de irse.</summary>
        const int k_MinGreed = 220;

        const int k_MaxGreed = 650;

        /// <summary>
        /// El estado de la partida, compartido por todos los bots. Estatico porque vive uno solo
        /// por partida; la comparacion con null de Unity lo da por perdido cuando la escena cambia.
        /// </summary>
        static NetworkGameState s_GameState;

        int m_Greed;

        float m_NextRaidThink;

        BotRaidGoal m_RaidGoal;

        bool m_HasRaidPoint;

        Vector3 m_RaidPoint;

        float m_RaidStopRadius;

        float m_DetourUntil;

        Vector3 m_LastRaidPosition;

        float m_NextRaidStuckCheck;

        /// <summary>
        /// Decide a donde va el bot en una incursion. Devuelve false si no es una partida de
        /// extraccion en juego, y entonces el bot hace lo de siempre.
        /// </summary>
        /// <remarks>
        /// La decision en si es <see cref="ExtractionLogic.DecideBotGoal"/>, que es pura y tiene
        /// tests; aca solo se le pasan los datos y se traduce a un punto en el mapa.
        /// </remarks>
        /// <summary>True mientras juega al futbol: camina a la pelota aunque este peleando.</summary>
        bool m_Football;

        bool UpdateRaid()
        {
            if (s_GameState == null)
            {
                s_GameState = FindAnyObjectByType<NetworkGameState>();
                if (s_GameState == null)
                {
                    return false;
                }
            }

            bool playing = s_GameState.Phase == MatchPhase.Normal || s_GameState.Phase == MatchPhase.DoubleKills;

            // Futbol: la pelota manda. Se recalcula cada frame porque la pelota se mueve rapido;
            // es una cuenta de vectores, no busca nada.
            m_Football = s_GameState.IsFootball && playing && s_GameState.PitchReady;
            if (m_Football)
            {
                var ball = s_GameState.BallPosition;
                // Por equipos, al arco rival; sin equipo (no deberia pasar en futbol), al mas cerca.
                byte team = s_GameState.TeamOf(m_Self);
                var goal = team != FootballTeams.None
                    ? FootballTeams.TargetGoal(team, s_GameState.GoalA, s_GameState.GoalB)
                    : FootballLogic.NearestGoal(ball, s_GameState.GoalA, s_GameState.GoalB);
                // Si la pelota quedo al lado o detras del arco, primero la saca al frente: solo
                // entra de frente.
                var target = FootballLogic.ShotTarget(ball, goal, FootballLogic.GoalInward(goal, s_GameState.PitchCentre));
                m_RaidPoint = FootballLogic.BotApproachPoint(m_Self.physicsWrapper.Transform.position, ball, target);
                m_RaidStopRadius = 0.15f;
                m_HasRaidPoint = true;
                return true;
            }

            if (!s_GameState.IsExtraction || !playing)
            {
                m_HasRaidPoint = false;
                return false;
            }

            if (Time.time < m_NextRaidThink)
            {
                return true;
            }

            m_NextRaidThink = Time.time + k_RaidThinkInterval;

            int index = s_GameState.IndexOf(m_Self.OwnerClientId);
            if (index < 0 || s_GameState.Scores[index].Status != RaidStatus.InRaid)
            {
                m_HasRaidPoint = false;
                return false;
            }

            var entry = s_GameState.Scores[index];
            var position = m_Self.physicsWrapper.Transform.position;

            int exit = ExtractionLogic.FindOpenExit(position, s_GameState.Zones, NetworkTime.time);
            m_RaidGoal = ExtractionLogic.DecideBotGoal(entry.Carried, s_GameState.TimeRemaining, exit >= 0, m_Greed);

            if (m_RaidGoal == BotRaidGoal.Extract && exit >= 0)
            {
                var zone = s_GameState.Zones[exit];
                m_RaidPoint = zone.Position;
                // Hasta bien adentro del circulo: parado en el borde, un empujon lo saca.
                m_RaidStopRadius = zone.Radius * 0.4f;
                m_HasRaidPoint = true;
                return true;
            }

            int loot = ExtractionLogic.FindNearestLoot(position, s_GameState.Loot);
            if (loot >= 0 &&
                ExtractionLogic.FlatSqrDistance(position, s_GameState.Loot[loot].Position) <=
                k_LootSearchRadius * k_LootSearchRadius)
            {
                m_RaidPoint = s_GameState.Loot[loot].Position;
                m_RaidStopRadius = 0.4f;
                m_HasRaidPoint = true;
            }
            else
            {
                m_HasRaidPoint = false;
            }

            return true;
        }

        // ── Camino ────────────────────────────────────────────────────────────────────────────

        /// <summary>Cada cuanto se recalcula el camino aunque el destino no se haya movido.</summary>
        const float k_RepathInterval = 0.75f;

        /// <summary>Cuanto se tiene que mover el destino para recalcular antes de tiempo.</summary>
        const float k_RepathGoalShift = 1.5f;

        /// <summary>A que distancia de una esquina se la da por pasada y se apunta a la siguiente.</summary>
        const float k_CornerReachedRadius = 0.7f;

        NavMeshPath m_Path;

        readonly Vector3[] m_Corners = new Vector3[32];

        int m_CornerCount;

        int m_CornerIndex;

        float m_NextRepath;

        Vector3 m_PathGoal;

        /// <summary>
        /// La direccion para ir de <paramref name="from"/> a <paramref name="to"/>. Si nada se
        /// cruza, derecho: es lo mas preciso, y empujar la pelota necesita precision. Si hay un
        /// contenedor o un auto en el medio, sigue el NavMesh que <see cref="ArenaBuilder"/>
        /// hornea con el mapa de cada modo. Sin NavMesh (o sin camino) vuelve a ir derecho, y el
        /// chequeo de trabado de quien llama se encarga del resto.
        /// </summary>
        Vector3 SteerTowards(Vector3 from, Vector3 to)
        {
            var straight = (to - from).WithY(0f).normalized;

            if (!NavMesh.Raycast(from, to, out _, NavMesh.AllAreas))
            {
                m_CornerCount = 0;
                return straight;
            }

            if (Time.time >= m_NextRepath ||
                (to - m_PathGoal).WithY(0f).sqrMagnitude > k_RepathGoalShift * k_RepathGoalShift)
            {
                Repath(from, to);
            }

            while (m_CornerIndex < m_CornerCount &&
                   (m_Corners[m_CornerIndex] - from).WithY(0f).sqrMagnitude <
                   k_CornerReachedRadius * k_CornerReachedRadius)
            {
                m_CornerIndex++;
            }

            if (m_CornerIndex >= m_CornerCount)
            {
                return straight;
            }

            var toCorner = (m_Corners[m_CornerIndex] - from).WithY(0f);
            return toCorner.sqrMagnitude > 0.0001f ? toCorner.normalized : straight;
        }

        void Repath(Vector3 from, Vector3 to)
        {
            m_NextRepath = Time.time + k_RepathInterval;
            m_PathGoal = to;
            m_CornerCount = 0;
            m_CornerIndex = 0;

            if (!NavMesh.SamplePosition(from, out var start, 2f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(to, out var end, 3f, NavMesh.AllAreas))
            {
                return;
            }

            m_Path ??= new NavMeshPath();
            if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, m_Path) ||
                m_Path.status == NavMeshPathStatus.PathInvalid)
            {
                return;
            }

            m_CornerCount = m_Path.GetCornersNonAlloc(m_Corners);
            // La esquina 0 es donde esta parado.
            m_CornerIndex = m_CornerCount > 1 ? 1 : m_CornerCount;
        }

        /// <summary>
        /// Camina hacia el punto de la incursion por <see cref="SteerTowards"/>. Si igual se traba
        /// contra algo, se desvia un rato paseando y vuelve a intentar.
        /// </summary>
        void MoveToRaidPoint(bool aim = true)
        {
            var position = m_Self.physicsWrapper.Transform.position;

            if (Time.time < m_DetourUntil)
            {
                Wander();
                return;
            }

            var toPoint = (m_RaidPoint - position).WithY(0f);
            if (toPoint.sqrMagnitude <= m_RaidStopRadius * m_RaidStopRadius)
            {
                // Llego: en la salida se queda quieto, que es lo que hace correr el reloj.
                Stop();
                return;
            }

            if (Time.time >= m_NextRaidStuckCheck)
            {
                m_NextRaidStuckCheck = Time.time + 1f;
                if ((position - m_LastRaidPosition).sqrMagnitude < 0.25f)
                {
                    m_DetourUntil = Time.time + Random.Range(1f, 2f);
                    m_WanderDirection = Quaternion.Euler(0f, Random.Range(60f, 300f), 0f) * toPoint.normalized;
                    m_NextWanderChange = m_DetourUntil;
                }

                m_LastRaidPosition = position;
            }

            var direction = SteerTowards(position, m_RaidPoint);
            m_Self.ServerSetMovementDirection(direction);
            if (aim)
            {
                m_Self.ServerSetAimDirection(direction);
            }
        }
    }
}
