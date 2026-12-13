using System;
using Mirror;
using VersusD.Gameplay.Configuration;
using VersusD.Utils;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Common data and RPCs for the CharSelect stage.
    /// </summary>
    public class NetworkCharSelection : NetworkBehaviour
    {
        public enum SeatState : byte
        {
            Inactive,
            Active,
            LockedIn,
        }

        /// <summary>
        /// Describes one of the players in the session, and their current character-select status.
        /// </summary>
        public struct SessionPlayerState : IEquatable<SessionPlayerState>
        {
            public ulong ClientId;

            // Stable master-server player id. Unlike ClientId (the server-side
            // connectionId, which a remote client never learns), this is known to
            // both server and client, so a client can locate its own row.
            public string PlayerId;

            public string PlayerName;

            public int PlayerNumber; // this player's assigned "P#". (0=P1, 1=P2, etc.)
            public int SeatIdx; // the latest seat they were in. -1 means none
            public float LastChangeTime;

            public SeatState SeatState;


            public SessionPlayerState(ulong clientId, string playerId, string name, int playerNumber, SeatState state, int seatIdx = -1, float lastChangeTime = 0)
            {
                ClientId = clientId;
                PlayerId = playerId;
                PlayerNumber = playerNumber;
                SeatState = state;
                SeatIdx = seatIdx;
                LastChangeTime = lastChangeTime;
                PlayerName = name;
            }

            public bool Equals(SessionPlayerState other)
            {
                return ClientId == other.ClientId &&
                       PlayerId == other.PlayerId &&
                       PlayerName == other.PlayerName &&
                       PlayerNumber == other.PlayerNumber &&
                       SeatIdx == other.SeatIdx &&
                       LastChangeTime.Equals(other.LastChangeTime) &&
                       SeatState == other.SeatState;
            }
        }

        public readonly SyncList<SessionPlayerState> sessionPlayers = new SyncList<SessionPlayerState>();

        /// <summary>
        /// El equipo que eligio cada jugador, por PlayerId. Aparte de <see cref="sessionPlayers"/>
        /// porque ese struct se rearma entero en cada cambio de asiento y perderia el campo.
        /// </summary>
        public readonly SyncDictionary<string, byte> clubChoices = new SyncDictionary<string, byte>();

        /// <summary>
        /// Un jugador elige su equipo. Como con el asiento, quien es sale del que manda el comando,
        /// no de un id que mande el cliente; y el indice se valida contra la lista de barras.
        /// </summary>
        [Command(requiresAuthority = false)]
        public void CmdSetClub(byte club, NetworkConnectionToClient sender = null)
        {
            if (!ClubColors.IsValid(club) || m_IsSessionClosed) return;

            ulong clientId = (ulong)(uint)(sender?.connectionId ?? 0);
            foreach (var player in sessionPlayers)
            {
                if (player.ClientId != clientId || string.IsNullOrEmpty(player.PlayerId)) continue;
                clubChoices[player.PlayerId] = club;
                ClubSettings.Set(player.PlayerId, club);
                return;
            }
        }

        /// <summary>El equipo de un jugador de la sala: el elegido, o el de su numero.</summary>
        public byte ClubOf(SessionPlayerState player) =>
            !string.IsNullOrEmpty(player.PlayerId) && clubChoices.TryGetValue(player.PlayerId, out byte club)
                ? club
                : ClubColors.DefaultFor(player.PlayerNumber);

        public Avatar[] AvatarConfiguration;

        [SyncVar]
        bool m_IsSessionClosed;

        /// <summary>
        /// When this becomes true, the session is closed and in process of terminating (switching to gameplay).
        /// </summary>
        public bool IsSessionClosed
        {
            get => m_IsSessionClosed;
            set => m_IsSessionClosed = value;
        }

        /// <summary>
        /// Server notification when a client requests a different session-seat, or locks in their seat choice
        /// </summary>
        public event Action<ulong, int, bool> OnClientChangedSeat;

        /// <summary>
        /// Modo de la proxima partida. Lo elige el lider de la sala (ver <see cref="LeaderPlayerId"/>)
        /// y todos lo ven. Sin hook: la UI lo lee cada frame y el servidor lo copia a
        /// <see cref="MatchSettings.Mode"/> en el mismo Command que lo cambia.
        /// </summary>
        [SyncVar]
        GameMode m_Mode = MatchSettings.DefaultMode;

        public GameMode Mode => m_Mode;

        /// <summary>
        /// PlayerId del master server de quien puede elegir el modo: el humano con el numero de
        /// jugador mas bajo. Un PlayerId y no un connectionId, porque un cliente remoto no conoce
        /// su propio connectionId (siempre ve 0).
        /// </summary>
        [SyncVar]
        string m_LeaderPlayerId;

        public string LeaderPlayerId => m_LeaderPlayerId;

        float m_NextLeaderCheck;

        public override void OnStartServer()
        {
            // El proceso recuerda el ultimo modo elegido: la revancha arranca en el mismo modo.
            m_Mode = MatchSettings.Mode;
        }

        void Update()
        {
            if (!isServer || UnityEngine.Time.unscaledTime < m_NextLeaderCheck) return;
            m_NextLeaderCheck = UnityEngine.Time.unscaledTime + 0.5f;

            string leader = FindLeaderPlayerId(out _);
            if (leader != m_LeaderPlayerId)
            {
                m_LeaderPlayerId = leader;
            }
        }

        /// <summary>Server-only: el humano con el numero de jugador mas bajo.</summary>
        string FindLeaderPlayerId(out ulong leaderClientId)
        {
            leaderClientId = ulong.MaxValue;
            int best = int.MaxValue;
            string id = null;
            foreach (var p in sessionPlayers)
            {
                if (BotDirector.IsBot(p.ClientId)) continue;
                if (p.PlayerNumber < best)
                {
                    best = p.PlayerNumber;
                    id = p.PlayerId;
                    leaderClientId = p.ClientId;
                }
            }

            return id;
        }

        [Command(requiresAuthority = false)]
        public void CmdSetMode(GameMode mode, NetworkConnectionToClient sender = null)
        {
            // SECURITY: el byte viene del cliente; un valor fuera del enum no se acepta.
            if (!Enum.IsDefined(typeof(GameMode), mode)) return;
            if (m_IsSessionClosed) return;

            ulong clientId = (ulong)(uint)(sender?.connectionId ?? 0);
            FindLeaderPlayerId(out ulong leaderClientId);
            if (clientId != leaderClientId) return;

            m_Mode = mode;
            MatchSettings.Mode = mode;
        }

        /// <summary>
        /// Command to notify the server that a client has chosen a seat. The calling client's identity is
        /// taken from the command sender (server-authoritative) rather than trusting a client-supplied id.
        /// </summary>
        [Command(requiresAuthority = false)]
        public void CmdChangeSeat(int seatIdx, bool lockedIn, NetworkConnectionToClient sender = null)
        {
            ulong clientId = (ulong)(uint)(sender?.connectionId ?? 0);
            OnClientChangedSeat?.Invoke(clientId, seatIdx, lockedIn);
        }

        /// <summary>
        /// Server-side equivalent of <see cref="CmdChangeSeat"/>, for participants that have no
        /// client to send a Command from — i.e. bots. It deliberately raises the very same event,
        /// so a bot's seat choice is subject to the identical rules a player's is: it can have its
        /// seat sniped by someone who locks in first, it can't change its mind after the session
        /// closes, and it counts towards closing the session.
        /// </summary>
        /// <param name="clientId">The bot's (fake) connection id.</param>
        public void ServerRequestSeatChange(ulong clientId, int seatIdx, bool lockedIn)
        {
            if (!isServer)
            {
                return;
            }

            OnClientChangedSeat?.Invoke(clientId, seatIdx, lockedIn);
        }
    }
}
