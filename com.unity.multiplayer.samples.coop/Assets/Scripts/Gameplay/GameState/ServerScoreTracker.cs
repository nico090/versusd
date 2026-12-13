using Mirror;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.Messages;
using VersusD.Infrastructure;
using UnityEngine;
using VContainer;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Server-only component that listens to death events and applies the PvPvE deathmatch scoring
    /// rules. Las reglas en si —quien cobra, cuanto, y que muertes no pagan— estan en
    /// <see cref="DeathmatchScoring"/>; aca queda el cableado de red: escribir el resultado en
    /// NetworkGameState para que los clientes vean el puntaje vivo, y empujar una linea de kill
    /// feed por cada muerte que la merezca.
    /// Must live on the same GameObject as ServerBossRoomState and NetworkGameState.
    /// </summary>
    [RequireComponent(typeof(NetworkGameState))]
    public class ServerScoreTracker : NetworkBehaviour
    {
        NetworkGameState m_NetworkGameState;

        [Inject]
        ISubscriber<LifeStateChangedEventMessage> m_LifeStateSubscriber;

        void Awake()
        {
            m_NetworkGameState = GetComponent<NetworkGameState>();
        }

        public override void OnStartServer()
        {
            var gameState = GetComponent<ServerBossRoomState>();
            if (gameState != null)
                gameState.Container.Inject(this);

            m_LifeStateSubscriber?.Subscribe(OnDeath);
        }

        public override void OnStopServer()
        {
            m_LifeStateSubscriber?.Unsubscribe(OnDeath);
        }

        void OnDeath(LifeStateChangedEventMessage msg)
        {
            // Las reglas viven en DeathmatchScoring, que es pura y esta cubierta por tests. Aca
            // queda solo lo que necesita la red: escribir el puntaje y mandar el kill feed.
            var award = DeathmatchScoring.Resolve(msg, m_NetworkGameState.Phase);
            if (!award.Scores)
            {
                return;
            }

            // En extraccion el puntaje es solo lo que se saca por una salida: matar no suma
            // puntos, suma el bolso del caido, que hay que ir a levantar. Los contadores de kills
            // se siguen llevando para la tabla final.
            // En futbol pasa lo mismo: solo valen los goles.
            int points = MatchSettings.KillsScore(m_NetworkGameState.Mode) ? award.Points : 0;

            m_NetworkGameState.AwardKill(msg.KillerClientId, points, award.PlayerKills, award.NpcKills,
                award.KilledBoss);

            if (!award.ShowsInKillFeed)
            {
                return;
            }

            string killerName = string.IsNullOrEmpty(msg.KillerName)
                ? m_NetworkGameState.GetPlayerName(msg.KillerClientId)
                : msg.KillerName;

            m_NetworkGameState.BroadcastKill(killerName, msg.CharacterName, points);
        }
    }
}
