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
    // Futbol: pelota, cancha, equipos y goles.
    public partial class NetworkGameState
    {
        public Vector3 BallVelocity => m_BallVelocity;

        public bool PitchReady => m_PitchReady;

        public Vector3 GoalA => m_GoalA;

        public Vector3 GoalB => m_GoalB;

        public Vector3 PitchCentre => m_PitchCentre;

        public byte TeamClubA => m_TeamClubA;

        public byte TeamClubB => m_TeamClubB;

        public int GoalsA => m_GoalsA;

        public int GoalsB => m_GoalsB;

        /// <summary>Cuantos equipos hay en la partida (2 en el futbol; 2 a 4 en la extraccion).</summary>
        public int TeamCount => m_TeamCount;

        public byte ClubOfTeam(byte team) =>
            team == FootballTeams.C ? m_TeamClubC
            : team == FootballTeams.D ? m_TeamClubD
            : FootballTeams.ClubOf(team, m_TeamClubA, m_TeamClubB);

        byte[] TeamClubs()
        {
            var clubs = new byte[Mathf.Clamp(m_TeamCount, 2, FootballTeams.MaxTeams)];
            for (int i = 0; i < clubs.Length; i++) clubs[i] = ClubOfTeam((byte)(i + 1));
            return clubs;
        }

        public int GoalsOf(byte team) => team == FootballTeams.A ? m_GoalsA : team == FootballTeams.B ? m_GoalsB : 0;

        /// <summary>
        /// Lo que lleva hecho un equipo: goles en el futbol, guita sacada entre todos en la
        /// extraccion. De los dos lados: sale de los SyncVars o de la tabla.
        /// </summary>
        public int TeamScoreOf(byte team)
        {
            if (team == FootballTeams.None) return 0;
            if (m_Mode == GameMode.Football) return GoalsOf(team);

            int total = 0;
            for (int i = 0; i < Scores.Count; i++)
            {
                if (Scores[i].Team == team) total += Scores[i].Score;
            }

            return total;
        }

        /// <summary>
        /// Server-only, extraccion: copia la guita sacada de cada equipo a sus filas
        /// (<see cref="ScoreEntry.TeamScore"/>). Escribe solo las filas que cambian.
        /// </summary>
        public void RefreshTeamScores()
        {
            if (!isServer || !IsTeamMode || m_Mode == GameMode.Football) return;
            var totals = new int[FootballTeams.MaxTeams + 1];
            for (int t = 1; t <= FootballTeams.MaxTeams; t++) totals[t] = TeamScoreOf((byte)t);
            for (int i = 0; i < Scores.Count; i++)
            {
                var entry = Scores[i];
                int total = entry.Team <= FootballTeams.MaxTeams ? totals[entry.Team] : 0;
                if (entry.TeamScore == total) continue;
                entry.TeamScore = total;
                Scores[i] = entry;
            }
        }

        /// <summary>En el cliente: gol del equipo (equipo, quien la metio, si fue en contra).</summary>
        public event Action<byte, string, bool> OnTeamGoalEvent;

        /// <summary>
        /// Server-only: los dos clubes de la partida, a partir de lo que eligio cada uno en la
        /// sala. Va antes de registrar a nadie: cada fila nace con el color de su equipo.
        /// </summary>
        public void PrepareTeams(IReadOnlyList<int> chosenClubs)
        {
            if (!isServer || !IsTeamMode) return;
            // Por locales: un SyncVar pasado por out saltea el setter que genera el Weaver y el
            // valor no viajaria a los clientes.
            int count = m_Mode == GameMode.Extraction
                ? FootballTeams.ExtractionTeamCount(chosenClubs?.Count ?? 0)
                : 2;
            var clubs = FootballTeams.PickClubs(chosenClubs, count);
            m_TeamCount = (byte)clubs.Length;
            m_TeamClubA = clubs[0];
            m_TeamClubB = clubs.Length > 1 ? clubs[1] : clubs[0];
            m_TeamClubC = clubs.Length > 2 ? clubs[2] : (byte)0;
            m_TeamClubD = clubs.Length > 3 ? clubs[3] : (byte)0;
            m_GoalsA = m_GoalsB = 0;
            var names = new List<string>();
            foreach (var club in clubs) names.Add(ClubColors.At(club).Name);
            Debug.Log($"[Equipos] {string.Join(" contra ", names)}.");
        }

        /// <summary>El equipo de un jugador, o <see cref="FootballTeams.None"/>.</summary>
        public byte TeamOf(ulong clientId)
        {
            int i = IndexOf(clientId);
            return i < 0 ? FootballTeams.None : Scores[i].Team;
        }

        /// <summary>
        /// El equipo de un personaje, de los dos lados. En el servidor alcanza con la conexion;
        /// en un cliente remoto la conexion no se sabe y se busca por nombre, como hace el tinte.
        /// </summary>
        public byte TeamOf(ServerCharacter character)
        {
            if (character == null || character.IsNpc || !IsTeamMode) return FootballTeams.None;
            if (isServer) return TeamOf(character.OwnerClientId);

            var nameState = character.GetComponent<NetworkNameState>();
            string name = nameState != null ? nameState.Name : null;
            if (string.IsNullOrEmpty(name)) return FootballTeams.None;
            for (int i = 0; i < Scores.Count; i++)
            {
                if (Scores[i].PlayerName == name) return Scores[i].Team;
            }

            return FootballTeams.None;
        }

        /// <summary>True si los dos son jugadores del mismo equipo.</summary>
        public bool AreTeammates(ServerCharacter a, ServerCharacter b) =>
            a != null && b != null && a != b && FootballTeams.Teammates(TeamOf(a), TeamOf(b));

        /// <summary>
        /// Server-only: gol de <paramref name="team"/>. Suma al equipo (y a cada fila del equipo,
        /// ver <see cref="ScoreEntry.TeamScore"/>) y, si la toco ultimo uno del equipo, le anota
        /// el gol a el en su puntaje propio.
        /// </summary>
        public void AwardTeamGoal(byte team, ulong lastKicker)
        {
            if (!isServer || team == FootballTeams.None) return;

            int value = FootballLogic.GoalReward(m_Mode, Phase == MatchPhase.DoubleKills);
            if (team == FootballTeams.A) m_GoalsA += value;
            else m_GoalsB += value;
            int total = GoalsOf(team);

            string scorer = null;
            bool ownGoal = false;
            for (int i = 0; i < Scores.Count; i++)
            {
                var entry = Scores[i];
                bool changed = false;
                if (entry.Team == team && entry.TeamScore != total)
                {
                    entry.TeamScore = total;
                    changed = true;
                }

                if (entry.ClientId == lastKicker)
                {
                    scorer = entry.PlayerName;
                    ownGoal = entry.Team != team;
                    if (!ownGoal)
                    {
                        entry.Score += value;
                        changed = true;
                    }
                }

                if (changed) Scores[i] = entry;
            }

            RpcTeamGoal(team, scorer ?? string.Empty, ownGoal);
        }

        [ClientRpc]
        void RpcTeamGoal(byte team, string scorer, bool ownGoal)
        {
            OnTeamGoalEvent?.Invoke(team, scorer, ownGoal);
        }

        /// <summary>En el cliente: alguien hizo un gol (nombre, cuanto valio, si fue plata).</summary>
        public event Action<string, int, bool> OnGoalEvent;

        /// <summary>Server-only: donde quedaron los arcos y el medio de la cancha.</summary>
        public void SetPitch(Vector3 centre, Vector3 goalA, Vector3 goalB)
        {
            if (!isServer) return;
            m_PitchCentre = centre;
            m_GoalA = goalA;
            m_GoalB = goalB;
            m_PitchReady = true;
        }

        /// <summary>Server-only: la pelota en este frame. Mirror manda el valor a su ritmo.</summary>
        public void SetBall(Vector3 position, Vector3 velocity)
        {
            if (!isServer) return;
            m_BallPosition = position;
            m_BallVelocity = velocity;
        }

        /// <summary>
        /// Server-only: un gol de <paramref name="clientId"/>. En deathmatch suma puntos; en
        /// extraccion suma plata a lo que lleva encima, que todavia hay que sacar.
        /// </summary>
        public void AwardGoal(ulong clientId)
        {
            if (!isServer) return;

            int index = IndexOf(clientId);
            if (index < 0) return;

            var entry = Scores[index];
            int reward = FootballLogic.GoalReward(m_Mode, Phase == MatchPhase.DoubleKills);
            bool cash = m_Mode == GameMode.Extraction;

            if (cash)
            {
                // El que ya salio o cayo no cobra: su personaje no deberia ni tocar la pelota.
                if (entry.Status != RaidStatus.InRaid) return;
                entry.Carried += reward;
            }
            else
            {
                entry.Score += reward;
            }

            Scores[index] = entry;
            RpcGoal(entry.PlayerName, reward, cash);
        }

        [ClientRpc]
        void RpcGoal(string scorer, int reward, bool cash)
        {
            OnGoalEvent?.Invoke(scorer, reward, cash);
        }
    }
}
