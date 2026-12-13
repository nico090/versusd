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
    public struct ScoreEntry : IEquatable<ScoreEntry>
    {
        // Server-assigned connectionId. NOTE: never told to a remote client
        // (LocalConnectionId is 0 on every client), so clients must NOT use this
        // to identify their own row — match on PlayerId instead.
        public ulong ClientId;
        // Stable master-server PlayerId. Known on both sides (server via
        // SessionManager.GetPlayerId, client via ClientAuthPayload.Current.PlayerId),
        // so this is the correct key for a client to find its own entry.
        public string PlayerId;
        public string PlayerName;
        public int PlayerNumber;
        public int Score;
        /// <summary>Players killed. Used as the tie-breaker for the final ranking.</summary>
        public int PlayerKills;
        /// <summary>Minor NPCs (imps) killed. Informational, shown on the final table.</summary>
        public int NpcKills;
        /// <summary>True if this player landed the killing blow on the boss.</summary>
        public bool KilledBoss;

        /// <summary>
        /// True if this row is a bot rather than a person.
        /// </summary>
        /// <remarks>
        /// Recorded at registration, on the server, where the connection type still answers the
        /// question. It cannot be worked out later: by the time the final table is built the bots
        /// have gone, and their names are ordinary ones drawn from a pool, so nothing about the
        /// entry itself gives them away. Two things need it — the table, so a player can see who
        /// they were actually up against, and the ranked report, which must not submit them.
        /// </remarks>
        public bool IsBot;

        /// <summary>
        /// Extraccion: valor del botin que lleva encima y todavia no saco. Se pierde si cae o si
        /// lo agarra la cana; pasa a <see cref="Score"/> si llega a una salida.
        /// </summary>
        public int Carried;

        /// <summary>
        /// Extraccion: donde esta este jugador dentro de la incursion. En deathmatch es siempre
        /// <see cref="RaidStatus.None"/>, y la tabla final lo usa para saber de que modo viene.
        /// </summary>
        public RaidStatus Status;

        /// <summary>Extraccion: avance de la salida, de 0 a 100. 0 si no esta saliendo.</summary>
        public byte ExtractProgress;

        /// <summary>El equipo que eligio en la sala: indice en <c>ClubColors.All</c>.</summary>
        public byte Club;

        /// <summary>
        /// Futbol: el equipo (<see cref="FootballTeams.A"/> o <see cref="FootballTeams.B"/>). En
        /// los otros modos, <see cref="FootballTeams.None"/>. Con equipo, <see cref="Club"/> es el
        /// del equipo y no el que eligio en la sala: en la cancha hay dos colores.
        /// </summary>
        public byte Team;

        /// <summary>
        /// Futbol: los goles de su equipo. Va en cada fila (y no solo en el estado de la partida)
        /// para que la tabla final, que viaja sola a la escena de resultados, sepa quien gano.
        /// </summary>
        public int TeamScore;

        public bool Equals(ScoreEntry other) =>
            ClientId == other.ClientId &&
            PlayerId == other.PlayerId &&
            PlayerName == other.PlayerName &&
            PlayerNumber == other.PlayerNumber &&
            IsBot == other.IsBot &&
            Score == other.Score &&
            PlayerKills == other.PlayerKills &&
            NpcKills == other.NpcKills &&
            KilledBoss == other.KilledBoss &&
            Carried == other.Carried &&
            Status == other.Status &&
            ExtractProgress == other.ExtractProgress &&
            Club == other.Club &&
            Team == other.Team &&
            TeamScore == other.TeamScore;

        /// <summary>
        /// Deterministic ranking order: highest score first, then most player kills (the tie-break
        /// rule from the design doc — killing players beats farming imps), then ascending
        /// PlayerNumber as a final deterministic fallback. Every client/server sorts identically,
        /// so they all agree on the ordering — and therefore on who the winner is (sorted[0]).
        /// A plain score-only sort left tied rows in an undefined order, so different peers could
        /// disagree.
        /// </summary>
        /// <remarks>
        /// Por equipos, primero va el equipo que gano: la tabla final se lee de arriba hacia
        /// abajo como el resultado, y el primero de la tabla es del equipo ganador.
        /// </remarks>
        public static int CompareForRanking(ScoreEntry a, ScoreEntry b)
        {
            if (a.Team != FootballTeams.None && b.Team != FootballTeams.None && a.Team != b.Team)
            {
                int byTeam = b.TeamScore.CompareTo(a.TeamScore);
                if (byTeam != 0) return byTeam;
                // Empate: los equipos no se mezclan igual, primero el A.
                return a.Team.CompareTo(b.Team);
            }

            int byScore = b.Score.CompareTo(a.Score);
            if (byScore != 0) return byScore;

            int byKills = b.PlayerKills.CompareTo(a.PlayerKills);
            if (byKills != 0) return byKills;

            return a.PlayerNumber.CompareTo(b.PlayerNumber);
        }
    }

    /// <summary>
    /// Networked game state for a deathmatch session: owns the countdown timer, the match phase
    /// and the live scoreboard, and syncs all three to every client. This is the
    /// "MatchTimerManager + ScoreManager" of the PvPvE design doc.
    /// Lives on the same GameObject as ServerBossRoomState.
    /// </summary>
    /// <remarks>
    /// The timer and phase live here rather than in a separate MatchTimerManager component because
    /// the game-state GameObject is a scene object with a baked Mirror component layout: a
    /// NetworkBehaviour cannot be added to an already-spawned NetworkIdentity at runtime, and
    /// adding one in the scene would need an Editor session. Same logic, one fewer moving part.
    /// </remarks>
    public class NetworkGameState : NetworkBehaviour
    {
        /// <summary>Match length in seconds, for the deathmatch mode.</summary>
        public const float MatchDuration = DeathmatchRules.MatchDuration;

        /// <summary>
        /// Modo de esta partida. Lo fija el servidor antes de spawnear a nadie (ver
        /// <see cref="SetMode"/>) y los clientes lo leen para saber que HUD mostrar.
        /// </summary>
        /// <remarks>
        /// Sin hook a proposito: nadie necesita enterarse del cambio, solo leer el valor, y asi
        /// no hay logica que se quede muerta en el servidor dedicado (donde los hooks no corren).
        /// </remarks>
        [SyncVar]
        GameMode m_Mode = MatchSettings.DefaultMode;

        public GameMode Mode => m_Mode;

        public bool IsExtraction => m_Mode == GameMode.Extraction;
        public bool IsFootball => m_Mode == GameMode.Football;

        [SyncVar(hook = nameof(OnTimeRemainingSync))]
        float m_TimeRemaining = MatchDuration;

        public float TimeRemaining => m_TimeRemaining;

        public event Action<float, float> OnTimeRemainingChangedEvent;

        void OnTimeRemainingSync(float oldVal, float newVal) =>
            OnTimeRemainingChangedEvent?.Invoke(oldVal, newVal);

        /// <summary>Seconds left of the warm-up, before the match clock starts.</summary>
        /// <remarks>
        /// A clock of its own rather than a reuse of <see cref="m_TimeRemaining"/>. The match
        /// timer is read as "how much match is left" by everything downstream —
        /// <see cref="ServerBossSpawner"/> waits for it to fall under
        /// <see cref="DeathmatchRules.BossSpawnTimeRemaining"/> — so running the warm-up through it
        /// would put the boss on the map before the match had even started.
        /// </remarks>
        [SyncVar(hook = nameof(OnWarmupRemainingSync))]
        float m_WarmupRemaining;

        public float WarmupRemaining => m_WarmupRemaining;

        public event Action<float, float> OnWarmupRemainingChangedEvent;

        void OnWarmupRemainingSync(float oldVal, float newVal) =>
            OnWarmupRemainingChangedEvent?.Invoke(oldVal, newVal);

        [SyncVar(hook = nameof(OnPhaseSync))]
        MatchPhase m_Phase = MatchPhase.PreGame;

        public MatchPhase Phase => m_Phase;

        public event Action<MatchPhase, MatchPhase> OnPhaseChangedEvent;

        void OnPhaseSync(MatchPhase oldVal, MatchPhase newVal) =>
            OnPhaseChangedEvent?.Invoke(oldVal, newVal);

        /// <summary>Fired client-side when the server announces a phase change (banner/sfx).</summary>
        public event Action<MatchPhase> OnPhaseAnnouncedEvent;

        /// <summary>Fired client-side for every kill: killer, victim, points awarded.</summary>
        public event Action<string, string, int> OnKillFeedEvent;

        public readonly SyncList<ScoreEntry> Scores = new SyncList<ScoreEntry>();

        /// <summary>
        /// The effect zones currently on the ground. Server writes, everyone reads.
        /// </summary>
        /// <remarks>
        /// Lives here rather than on an object of its own because this component is already a
        /// NetworkBehaviour sitting on the match-state object, so the whole zone feature costs no
        /// new prefab and no new spawn registration — which in this project is the difference
        /// between a code change and an asset change that the Editor cache can quietly revert.
        /// <see cref="ServerZoneSpawner"/> owns every write; clients only draw what they find here.
        /// </remarks>
        public readonly SyncList<ZoneState> Zones = new SyncList<ZoneState>();

        /// <summary>
        /// Extraccion: el botin que hay en el piso. Lo escribe solo <see cref="ServerExtractionDirector"/>.
        /// </summary>
        public readonly SyncList<LootState> Loot = new SyncList<LootState>();

        /// <summary>
        /// Se dispara en el cliente por cada evento de la incursion que merece una linea en el
        /// feed: alguien salio, alguien levanto el trapo, cayo la cana.
        /// </summary>
        public event Action<string> OnRaidFeedEvent;

        // ── Pelota ────────────────────────────────────────────────────────────────────────────
        // La pelota no es un objeto de red: es estado de la partida, igual que el botin, asi no
        // hace falta un prefab registrado en el NetworkManager. La simula ServerFootballDirector
        // y los clientes la dibujan extrapolando con la velocidad entre un envio y el siguiente.
        // Sin hooks: el servidor dedicado no los corre y los clientes solo leen.

        [SyncVar] Vector3 m_BallPosition;
        [SyncVar] Vector3 m_BallVelocity;
        [SyncVar] bool m_PitchReady;
        [SyncVar] Vector3 m_GoalA;
        [SyncVar] Vector3 m_GoalB;
        [SyncVar] Vector3 m_PitchCentre;

        public Vector3 BallPosition => m_BallPosition;
        public Vector3 BallVelocity => m_BallVelocity;
        public bool PitchReady => m_PitchReady;
        public Vector3 GoalA => m_GoalA;
        public Vector3 GoalB => m_GoalB;
        public Vector3 PitchCentre => m_PitchCentre;

        // ── Equipos (futbol) ─────────────────────────────────────────────────────────────────
        // Sin hooks, por la misma razon que la pelota.

        [SyncVar] byte m_TeamClubA;
        [SyncVar] byte m_TeamClubB;
        [SyncVar] int m_GoalsA;
        [SyncVar] int m_GoalsB;

        // La extraccion puede tener hasta cuatro equipos (FootballTeams.ExtractionTeamCount).
        // Sin hooks y nunca bajo #if, como el resto.
        [SyncVar] byte m_TeamClubC;
        [SyncVar] byte m_TeamClubD;
        [SyncVar] byte m_TeamCount = 2;

        /// <summary>
        /// True si la partida se juega por equipos: el futbol (gana el que hace mas goles) y la
        /// extraccion (gana el equipo que saca mas guita entre todos). El deathmatch es de a uno.
        /// </summary>
        public bool IsTeamMode => m_Mode == GameMode.Football || m_Mode == GameMode.Extraction;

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

        /// <summary>
        /// Accumulator for the once-per-second timer write. Updating the SyncVar every frame would
        /// push 60 messages/second at every client for a number that only ever shows two digits;
        /// the HUD interpolates the in-between second locally.
        /// </summary>
        float m_SecondAccumulator;

        /// <summary>
        /// Se dispara en cada cliente cuando arranca el estado de partida.
        /// </summary>
        /// <remarks>
        /// Aca colgaba un <c>DeathmatchHUD.EnsureInstance()</c> directo, que ataba el gameplay al
        /// assembly de UI. La HUD se suscribe sola a este evento, asi la flecha va en la direccion
        /// unica que Unity permite: UI conoce al gameplay, no al reves.
        ///
        /// No corre en el servidor dedicado headless, que no es cliente y por lo tanto nunca
        /// ejecuta <c>OnStartClient</c> — que es justo lo que se quiere: alli no hay HUD que crear.
        /// </remarks>
        public static event Action ClientStarted;

        /// <summary>El estado de la partida en curso, en el servidor. Lo usa <see cref="ServerImpacts"/>.</summary>
        public static NetworkGameState Current { get; private set; }

        /// <summary>
        /// Una explosion para que la vean todos: la dibuja <see cref="VisualEffects.ClientMayhem"/>.
        /// No cambia ningun estado, es solo lo que se ve.
        /// </summary>
        [ClientRpc]
        public void RpcBoom(Vector3 at, float radius, byte kind)
        {
            VisualEffects.ClientMayhem.Boom(at, radius, (VisualEffects.ClientMayhem.Kind)kind);
        }

        public override void OnStartServer()
        {
            Current = this;
            ServerCharacter.AreTeammates = AreTeammates;
            m_IsDedicated = DedicatedServerBootstrapper.Current != null;
        }

        /// <summary>
        /// Si la partida corre en un servidor dedicado. Los clientes lo leen para saber quien le
        /// reporta la incursion al master: el servidor dedicado por todos, o en una partida por
        /// relay cada jugador la suya (ver ClientRaidReporter). Sin hook: solo se lee.
        /// </summary>
        [SyncVar] bool m_IsDedicated;

        public bool IsDedicatedServer => m_IsDedicated;

        public override void OnStopServer()
        {
            if (Current == this) Current = null;
            if (ServerCharacter.AreTeammates == (Func<ServerCharacter, ServerCharacter, bool>)AreTeammates)
            {
                ServerCharacter.AreTeammates = null;
            }
        }

        public override void OnStartClient()
        {
            ClientStarted?.Invoke();
        }

        /// <summary>
        /// Server-only: open the warm-up. The match clock itself starts
        /// <see cref="DeathmatchRules.WarmupDuration"/> seconds later, in <see cref="Update"/>.
        /// Idempotent.
        /// </summary>
        public void StartMatch()
        {
            if (!isServer || m_Phase != MatchPhase.PreGame) return;

            m_TimeRemaining = MatchSettings.DurationFor(m_Mode);
            m_WarmupRemaining = DeathmatchRules.WarmupDuration;
            m_SecondAccumulator = 0f;
            SetPhase(MatchPhase.Warmup);
        }

        void Update()
        {
            if (!isServer) return;

            if (m_Phase == MatchPhase.Warmup)
            {
                TickWarmup();
                return;
            }

            if (m_Phase != MatchPhase.Normal && m_Phase != MatchPhase.DoubleKills) return;

            m_SecondAccumulator += Time.deltaTime;
            if (m_SecondAccumulator < 1f && m_TimeRemaining > 1f)
            {
                // Not a full second yet, and we're not about to hit zero — nothing to publish.
                return;
            }

            m_TimeRemaining = Mathf.Max(0f, m_TimeRemaining - m_SecondAccumulator);
            m_SecondAccumulator = 0f;

            if (m_TimeRemaining <= 0f)
            {
                SetPhase(MatchPhase.Ended);
            }
            else if (m_Phase == MatchPhase.Normal && m_TimeRemaining <= MatchSettings.FinalStretchFor(m_Mode))
            {
                SetPhase(MatchPhase.DoubleKills);
            }
        }

        /// <summary>
        /// Server-only: run down the warm-up clock, then hand over to the match proper.
        /// </summary>
        /// <remarks>
        /// Published once a second for the same reason the match timer is — the number on screen
        /// only ever shows two digits, and the HUD ticks the in-between second locally.
        /// </remarks>
        void TickWarmup()
        {
            m_SecondAccumulator += Time.deltaTime;
            if (m_SecondAccumulator < 1f && m_WarmupRemaining > 1f)
            {
                return;
            }

            m_WarmupRemaining = Mathf.Max(0f, m_WarmupRemaining - m_SecondAccumulator);
            m_SecondAccumulator = 0f;

            if (m_WarmupRemaining <= 0f)
            {
                // The match clock has been sitting at its full length all through the warm-up, so
                // there is nothing to reset here: this is simply the moment it starts moving.
                SetPhase(MatchPhase.Normal);
            }
        }

        /// <summary>
        /// Server-only: fija el modo de la partida. Tiene que llamarse antes de registrar a los
        /// jugadores, porque el modo decide con que estado arranca cada fila de la tabla.
        /// </summary>
        public void SetMode(GameMode mode)
        {
            if (!isServer || m_Phase != MatchPhase.PreGame) return;
            m_Mode = mode;
            m_TimeRemaining = MatchSettings.DurationFor(mode);
        }

        /// <summary>
        /// Server-only: termina la partida antes de tiempo. Lo usa la extraccion cuando ya no
        /// queda nadie adentro.
        /// </summary>
        public void EndMatchEarly()
        {
            if (!isServer) return;
            if (m_Phase == MatchPhase.Ended || m_Phase == MatchPhase.PreGame) return;
            SetPhase(MatchPhase.Ended);
        }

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

        /// <summary>Server-only: change phase and announce it to clients.</summary>
        void SetPhase(MatchPhase phase)
        {
            if (m_Phase == phase) return;
            m_Phase = phase;

            // Damage immunity is a property of the phase, not of any one character, so it is
            // switched here — the one place the phase can change — rather than pushed to every
            // ServerCharacter as players spawn, respawn and join late.
            ServerCharacter.MatchWarmup = phase == MatchPhase.Warmup;

            RpcAnnouncePhase(phase);
        }

        [ClientRpc]
        void RpcAnnouncePhase(MatchPhase phase)
        {
            OnPhaseAnnouncedEvent?.Invoke(phase);
        }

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
