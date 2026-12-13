using System;
using System.Collections.Generic;
using Mirror;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using UnityEngine;
using VersusD.DedicatedServer;
using VersusD.Utils;

namespace VersusD.Gameplay.GameState
{
    // Extraccion: feed de la incursion y estado de cada jugador.
    public partial class NetworkGameState
    {
        /// <summary>Server-only: manda una linea al feed de la incursion de todos.</summary>
        public void BroadcastRaidEvent(string line)
        {
            if (!isServer) return;
            RpcRaidFeed(line);
        }

        [ClientRpc]
        void RpcRaidFeed(string line)
        {
            OnRaidFeedEvent?.Invoke(line);
        }

        /// <summary>Indice de la fila de un jugador, o -1.</summary>
        public int IndexOf(ulong clientId)
        {
            for (int i = 0; i < Scores.Count; i++)
                if (Scores[i].ClientId == clientId) return i;
            return -1;
        }

        /// <summary>
        /// Server-only: reescribe la parte de extraccion de una fila. Solo escribe si algo cambio,
        /// porque cada escritura de un SyncList viaja a todos los clientes.
        /// </summary>
        public void SetRaidState(ulong clientId, int carried, RaidStatus status, byte extractProgress, int banked)
        {
            int i = IndexOf(clientId);
            if (i < 0) return;

            var entry = Scores[i];
            if (entry.Carried == carried && entry.Status == status && entry.ExtractProgress == extractProgress
                && entry.Score == banked)
            {
                return;
            }

            bool bankChanged = entry.Score != banked;
            entry.Carried = carried;
            entry.Status = status;
            entry.ExtractProgress = extractProgress;
            entry.Score = banked;
            Scores[i] = entry;

            // Por equipos lo que gana es la guita del equipo: cada fila la lleva.
            if (bankChanged) RefreshTeamScores();
        }
    }
}
