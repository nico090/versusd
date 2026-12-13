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
    // Jugadores en la tabla, bajas y puntos.
    public partial class NetworkGameState
    {
        /// <summary>Server-only: broadcast one line of kill feed to everyone.</summary>
        public void BroadcastKill(string killerName, string victimName, int points)
        {
            if (!isServer) return;
            RpcKillFeed(killerName, victimName, points);
        }

        [ClientRpc]
        void RpcKillFeed(string killerName, string victimName, int points)
        {
            OnKillFeedEvent?.Invoke(killerName, victimName, points);
        }

        /// <summary>
        /// Points a player kill is worth right now — doubled during the final phase.
        /// </summary>
        public int CurrentPlayerKillValue =>
            m_Phase == MatchPhase.DoubleKills
                ? DeathmatchRules.PointsPerPlayerKill * DeathmatchRules.DoubleKillsMultiplier
                : DeathmatchRules.PointsPerPlayerKill;

        /// <summary>Server-only: add a player to the scoreboard at match start.</summary>
        public void RegisterPlayer(ulong clientId, string playerId, string playerName, int playerNumber,
            bool isBot = false, int club = -1)
        {
            for (int i = 0; i < Scores.Count; i++)
                if (Scores[i].ClientId == clientId) return;

            byte chosen = ClubColors.IsValid(club) ? (byte)club : ClubColors.DefaultFor(playerNumber);
            byte team = FootballTeams.None;
            if (IsTeamMode)
            {
                var clubs = TeamClubs();
                var counts = new int[clubs.Length];
                for (int i = 0; i < Scores.Count; i++)
                {
                    int t = Scores[i].Team - 1;
                    if (t >= 0 && t < counts.Length) counts[t]++;
                }

                team = FootballTeams.Assign(counts, chosen, clubs);
                chosen = ClubOfTeam(team);
            }

            Scores.Add(new ScoreEntry
            {
                ClientId = clientId,
                PlayerId = playerId,
                PlayerName = playerName,
                PlayerNumber = playerNumber,
                Club = chosen,
                Team = team,
                TeamScore = TeamScoreOf(team),
                IsBot = isBot,
                Score = 0,
                Status = m_Mode == GameMode.Extraction ? RaidStatus.InRaid : RaidStatus.None,
            });
        }

        /// <summary>Server-only: remove a player from the scoreboard (e.g. on disconnect),
        /// so a player who left can't linger on the board or "win" while absent.</summary>
        public void RemovePlayer(ulong clientId)
        {
            for (int i = 0; i < Scores.Count; i++)
            {
                if (Scores[i].ClientId == clientId)
                {
                    Scores.RemoveAt(i);
                    return;
                }
            }
        }

        /// <summary>Server-only: name shown for a player on the scoreboard, or null if unknown.</summary>
        public string GetPlayerName(ulong clientId)
        {
            for (int i = 0; i < Scores.Count; i++)
                if (Scores[i].ClientId == clientId) return Scores[i].PlayerName;
            return null;
        }

        /// <summary>Server-only: apply a score delta (positive or negative) to a player.</summary>
        public void ApplyScoreDelta(ulong clientId, int delta)
        {
            AwardKill(clientId, delta, 0, 0, false);
        }

        /// <summary>
        /// Server-only: credit a kill. Bumps the score plus whichever per-category counter applies,
        /// in a single SyncList write so clients never see a half-updated row.
        /// </summary>
        public void AwardKill(ulong clientId, int points, int playerKills, int npcKills, bool killedBoss)
        {
            for (int i = 0; i < Scores.Count; i++)
            {
                if (Scores[i].ClientId == clientId)
                {
                    var entry = Scores[i];
                    entry.Score += points;
                    entry.PlayerKills += playerKills;
                    entry.NpcKills += npcKills;
                    entry.KilledBoss |= killedBoss;
                    Scores[i] = entry;
                    return;
                }
            }
        }
    }
}
