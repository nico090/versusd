using System.Collections;
using System.Collections.Generic;
using Mirror;
using VersusD.ConnectionManagement;
using VersusD.DedicatedServer;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.Messages;
using VersusD.Infrastructure;
using VersusD.Utils;
using Unity.Multiplayer.Samples.BossRoom;
using Unity.Multiplayer.Samples.Utilities;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Serialization;
using VContainer;
using Random = UnityEngine.Random;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Server specialization of core BossRoom game logic.
    /// </summary>
    [RequireComponent(typeof(NetcodeHooks), typeof(NetworkGameState), typeof(ServerScoreTracker))]
    public class ServerBossRoomState : GameStateBehaviour
    {
        [FormerlySerializedAs("m_NetworkWinState")]
        [SerializeField]
        PersistentGameState persistentGameState;

        public NetworkGameState networkGameState { get; private set; }

        [SerializeField]
        NetcodeHooks m_NetcodeHooks;

        [SerializeField]
        [Tooltip("Make sure this is included in the NetworkManager's list of prefabs!")]
        private GameObject m_PlayerPrefab;

        [SerializeField]
        [Tooltip("A collection of locations for spawning players")]
        private Transform[] m_PlayerSpawnPoints;

        private List<Transform> m_PlayerSpawnPointsList = null;

        /// <summary>Los puntos de aparicion, para que el mapa de cada modo los deje libres.</summary>
        public IReadOnlyList<Transform> PlayerSpawnPoints => m_PlayerSpawnPoints ?? System.Array.Empty<Transform>();

        // Scratch de PickSafestSpawnPoint. Reusados porque un respawn no tiene por que generar
        // basura, y porque los tres se llenan y vacian juntos.
        private readonly List<Transform> m_UsableSpawnPoints = new List<Transform>();
        private readonly List<Vector3> m_UsableSpawnPositions = new List<Vector3>();
        private readonly List<Vector3> m_LivingOpponentPositions = new List<Vector3>();

        public override GameState ActiveState { get { return GameState.BossRoom; } }

        private const float k_WinDelay = DeathmatchRules.PostMatchDelay;
        private const float k_RespawnDelay = DeathmatchRules.RespawnDelay;
        // Brief spawn protection so a freshly respawned player can't be instantly
        // re-killed at the spawn point (spawn-camping). Server-authoritative, and cancelled the
        // moment the player throws a punch — see ServerCharacter.CancelInvulnerability.
        private const float k_RespawnInvulnerability = DeathmatchRules.RespawnInvulnerability;

        /// <summary>
        /// Has the ServerBossRoomState already hit its initial spawn? (i.e. spawned players following load from character select).
        /// </summary>
        public bool InitialSpawnDone { get; private set; }

        bool m_ServerInitialized;
        bool m_MatchEnded;
        ServerBossSpawner m_BossSpawner;
        ServerZoneSpawner m_ZoneSpawner;

        /// <summary>Solo en modo extraccion; null en deathmatch.</summary>
        ServerExtractionDirector m_ExtractionDirector;

        /// <summary>La pelota: en los dos modos.</summary>
        ServerFootballDirector m_FootballDirector;

        bool IsExtraction => networkGameState != null && networkGameState.IsExtraction;

        /// <summary>
        /// Keeping the subscriber during this GameState's lifetime to allow disposing of subscription and re-subscribing
        /// when despawning and spawning again.
        /// </summary>
        [Inject] ISubscriber<LifeStateChangedEventMessage> m_LifeStateChangedEventMessageSubscriber;

        [Inject] ConnectionManager m_ConnectionManager;
        [Inject] PersistentGameState m_PersistentGameState;

        protected override void Awake()
        {
            base.Awake();
            networkGameState = GetComponent<NetworkGameState>();
            m_NetcodeHooks.OnNetworkSpawnHook += OnNetworkSpawn;
            m_NetcodeHooks.OnNetworkDespawnHook += OnNetworkDespawn;
        }

        void OnNetworkSpawn()
        {
            if (!m_NetcodeHooks.isServer || m_ServerInitialized)
            {
                if (!m_NetcodeHooks.isServer) enabled = false;
                return;
            }
            m_ServerInitialized = true;
            m_MatchEnded = false;
            m_PersistentGameState.Reset();
            m_LifeStateChangedEventMessageSubscriber.Subscribe(OnLifeStateChangedEventMessage);

            NetworkServer.OnConnectedEvent += OnServerClientConnected;
            NetworkServer.OnDisconnectedEvent += OnServerClientDisconnected;

            SessionManager<SessionPlayerData>.Instance.OnSessionStarted();

            // El modo se fija antes de spawnear a nadie: decide con que estado arranca cada fila
            // de la tabla (RegisterPlayer) y cuanto dura el reloj.
            networkGameState.SetMode(MatchSettings.Mode);
            Debug.Log($"[Partida] Modo {MatchSettings.Mode}.");

            // El mapa del modo, antes de que aparezca nadie: los puntos de aparicion quedan
            // libres en el plano, y la navegacion nueva ya esta horneada cuando llegan.
            ArenaBuilder.Build(gameObject.scene, MatchSettings.Mode);

            // La cancha y los equipos antes de que aparezca nadie (futbol y extraccion van por
            // equipos). Los arcos dicen cual es la mitad de cada equipo, y los clubes, de que
            // color nace cada fila de la tabla.
            m_FootballDirector = ServerFootballDirector.Create(m_PlayerSpawnPoints, networkGameState);
            if (networkGameState.IsTeamMode)
            {
                var chosen = new List<int>();
                foreach (var conn in NetworkServer.connections.Values)
                {
                    ulong id = (ulong)(uint)conn.connectionId;
                    var data = SessionManager<SessionPlayerData>.Instance.GetPlayerData(id);
                    string playerId = SessionManager<SessionPlayerData>.Instance.GetPlayerId(id);
                    chosen.Add(ClubSettings.For(playerId, data?.PlayerNumber ?? 0));
                }

                networkGameState.PrepareTeams(chosen);
            }

            // Mirror equivalent of NGO's OnLoadEventCompleted: the server has finished loading the
            // scene so spawn a character for every already-connected client.
            InitialSpawnDone = true;
            foreach (var conn in NetworkServer.connections.Values)
            {
                SpawnPlayer((ulong)(uint)conn.connectionId, false);
            }

            // Players are in — open the warm-up, which starts the match clock behind it. Both
            // spawners arm themselves now but hold off: the zones until the warm-up is over, and
            // the boss until the final minute of the match.
            ServerCharacter.MatchInputFrozen = false;
            networkGameState.StartMatch();
            // En el futbol no hay monstruos: ni oleadas, ni jefe. Solo personas y bots-jugadores.
            bool football = networkGameState.IsFootball;
            ServerWaveSpawner.SuppressedByMode = football;
            if (football)
            {
                RemoveMonsters();
            }
            else
            {
                m_BossSpawner = ServerBossSpawner.Create(m_PlayerSpawnPoints, networkGameState);
            }

            m_ZoneSpawner = ServerZoneSpawner.Create(m_PlayerSpawnPoints, networkGameState);

            if (IsExtraction)
            {
                m_ExtractionDirector = ServerExtractionDirector.Create(m_PlayerSpawnPoints, networkGameState);
            }
        }

        /// <summary>
        /// Apaga todos los spawners de la escena y saca a los monstruos que ya hubieran salido
        /// (los spawners arrancan con la escena, antes de que se sepa el modo).
        /// </summary>
        static void RemoveMonsters()
        {
            foreach (var spawner in FindObjectsByType<ServerWaveSpawner>(FindObjectsSortMode.None))
            {
                spawner.SetSpawnerEnabled(false);
            }

            foreach (var character in FindObjectsByType<ServerCharacter>(FindObjectsSortMode.None))
            {
                if (character != null && character.IsNpc && character.isServer)
                {
                    NetworkServer.Destroy(character.gameObject);
                }
            }
        }

        void OnNetworkDespawn()
        {
            if (!m_ServerInitialized) return;
            ServerWaveSpawner.SuppressedByMode = false;
            m_ServerInitialized = false;

            if (m_BossSpawner != null)
            {
                Destroy(m_BossSpawner.gameObject);
                m_BossSpawner = null;
            }

            if (m_ZoneSpawner != null)
            {
                // Its OnDestroy clears both the replicated list and the static boon table, so no
                // zone and no boon can survive into the next match.
                Destroy(m_ZoneSpawner.gameObject);
                m_ZoneSpawner = null;
            }
            if (m_ExtractionDirector != null)
            {
                Destroy(m_ExtractionDirector.gameObject);
                m_ExtractionDirector = null;
            }

            if (m_FootballDirector != null)
            {
                Destroy(m_FootballDirector.gameObject);
                m_FootballDirector = null;
            }

            ServerCharacter.MatchInputFrozen = false;
            // Both match-wide flags are statics, so a match that ended mid-warm-up would otherwise
            // leave the next one's players unkillable.
            ServerCharacter.MatchWarmup = false;

            if (m_LifeStateChangedEventMessageSubscriber != null)
            {
                m_LifeStateChangedEventMessageSubscriber.Unsubscribe(OnLifeStateChangedEventMessage);
            }

            NetworkServer.OnConnectedEvent -= OnServerClientConnected;
            NetworkServer.OnDisconnectedEvent -= OnServerClientDisconnected;

            // The symmetric half of the OnSessionStarted() above. It used to live only in
            // ServerPostGameState, which means the session was only ever ended when a match ran
            // all the way to the results screen — leave from the pause menu, lose the host, or
            // have the server change scene for any other reason and it never closed.
            //
            // That is not cosmetic. SessionManager.DisconnectClient keeps a player's data while
            // m_HasSessionStarted is true, so they can reconnect mid-match. With the flag stuck on,
            // the NEXT match treats everyone as a reconnection: PersistentPlayer sees
            // HasCharacterSpawned and reuses the old avatar guid instead of taking the one just
            // chosen, and ServerBossRoomState restores the previous match's position. The player
            // ends up with no character they can see. Ending the session here reinitialises that
            // data whatever route the match ended by.
            //
            // Safe to run twice: PostGame still calls it, and both halves are idempotent.
            SessionManager<SessionPlayerData>.Instance.OnSessionEnded();
        }

        void OnServerClientConnected(NetworkConnectionToClient conn)
        {
            // Late-join: spawn only if the initial wave is done and this player has no character yet.
            if (InitialSpawnDone && !PlayerServerCharacter.GetPlayerServerCharacter((ulong)(uint)conn.connectionId))
            {
                SpawnPlayer((ulong)(uint)conn.connectionId, true);
            }
        }

        void OnServerClientDisconnected(NetworkConnectionToClient conn)
        {
            // Remove the leaver from the live scoreboard so they can't keep a slot — or
            // "win" the match — while no longer connected.
            //
            // DESIGN NOTE (PLAN_1.0 BUG-1): this also means a player who drops for even a
            // moment loses their score. That's an accepted trade-off *because the scoreboard
            // is keyed by Mirror connectionId, which changes on reconnect* — so the score
            // couldn't survive a reconnect anyway. To make scores durable across brief
            // drops, re-key ScoreEntry/ApplyScoreDelta by the stable master-server PlayerId
            // and mark entries connected/disconnected instead of deleting them. Left as
            // follow-up: it's a networked-struct + reconnection change that needs in-game
            // validation.
            if (networkGameState != null)
            {
                networkGameState.RemovePlayer((ulong)(uint)conn.connectionId);
            }
        }

        void Update()
        {
            if (!m_ServerInitialized || m_MatchEnded || networkGameState == null) return;

            // Free-for-all: the clock is the only end condition. Whoever has the most points when
            // it hits zero wins (ties broken by player kills — see ScoreEntry.CompareForRanking).
            if (networkGameState.Phase == MatchPhase.Ended)
            {
                m_MatchEnded = true;
                FreezeAllPlayers();
                StartCoroutine(CoroGameOver(k_WinDelay));
            }
        }

        /// <summary>
        /// Server-only: stop everyone dead when the match ends, so nobody can squeeze in a kill
        /// while the final table is on screen. Movement and running actions are cancelled here and
        /// new input is rejected at the ServerCharacter command handlers.
        /// </summary>
        void FreezeAllPlayers()
        {
            ServerCharacter.MatchInputFrozen = true;

            foreach (var serverCharacter in PlayerServerCharacter.GetPlayerServerCharacters())
            {
                if (serverCharacter == null) continue;
                serverCharacter.ActionPlayer.ClearActions(true);
                serverCharacter.Movement.CancelMove();
            }
        }

        protected override void OnDestroy()
        {
            if (m_LifeStateChangedEventMessageSubscriber != null)
            {
                m_LifeStateChangedEventMessageSubscriber.Unsubscribe(OnLifeStateChangedEventMessage);
            }

            if (m_NetcodeHooks)
            {
                m_NetcodeHooks.OnNetworkSpawnHook -= OnNetworkSpawn;
                m_NetcodeHooks.OnNetworkDespawnHook -= OnNetworkDespawn;
            }

            base.OnDestroy();
        }

        void SpawnPlayer(ulong clientId, bool lateJoin)
        {
            Transform spawnPoint = null;

            if (m_PlayerSpawnPointsList == null || m_PlayerSpawnPointsList.Count == 0)
            {
                m_PlayerSpawnPointsList = new List<Transform>(m_PlayerSpawnPoints);
            }

            Debug.Assert(m_PlayerSpawnPointsList.Count > 0,
                $"PlayerSpawnPoints array should have at least 1 spawn points.");

            int index = Random.Range(0, m_PlayerSpawnPointsList.Count);
            spawnPoint = m_PlayerSpawnPointsList[index];
            m_PlayerSpawnPointsList.RemoveAt(index);

            var conn = NetworkServer.connections[(int)(uint)clientId];
            var playerNetworkObject = conn?.identity?.gameObject;

            var newPlayer = Instantiate(m_PlayerPrefab, Vector3.zero, Quaternion.identity);

            var newPlayerCharacter = newPlayer.GetComponent<ServerCharacter>();

            var physicsTransform = newPlayerCharacter.physicsWrapper.Transform;

            if (spawnPoint != null)
            {
                physicsTransform.SetPositionAndRotation(spawnPoint.position, spawnPoint.rotation);
            }

            PersistentPlayer persistentPlayer = null;
            var persistentPlayerExists = playerNetworkObject != null && playerNetworkObject.TryGetComponent(out persistentPlayer);
            Assert.IsTrue(persistentPlayerExists,
                $"Matching persistent PersistentPlayer for client {clientId} not found!");

            // pass character type from persistent player to avatar
            var networkAvatarGuidStateExists =
                newPlayer.TryGetComponent(out NetworkAvatarGuidState networkAvatarGuidState);

            Assert.IsTrue(networkAvatarGuidStateExists,
                $"NetworkCharacterGuidState not found on player avatar!");

            // if reconnecting, set the player's position and rotation to its previous state
            if (lateJoin)
            {
                SessionPlayerData? sessionPlayerData = SessionManager<SessionPlayerData>.Instance.GetPlayerData(clientId);
                if (sessionPlayerData is { HasCharacterSpawned: true })
                {
                    physicsTransform.SetPositionAndRotation(sessionPlayerData.Value.PlayerPosition, sessionPlayerData.Value.PlayerRotation);
                }
            }

            // instantiate new SyncVars with a default value to ensure they're ready for use on OnStartServer/OnStartClient
            networkAvatarGuidState.AvatarGuid = persistentPlayer.NetworkAvatarGuidState.AvatarGuid;

            // pass name from persistent player to avatar
            var playerName = persistentPlayer.NetworkNameState.Name;
            if (newPlayer.TryGetComponent(out NetworkNameState networkNameState))
            {
                networkNameState.Name = playerName;
            }

            // register player in the live scoreboard
            SessionPlayerData? scoreData = SessionManager<SessionPlayerData>.Instance.GetPlayerData(clientId);
            string scorePlayerId = SessionManager<SessionPlayerData>.Instance.GetPlayerId(clientId);
            int scoreNumber = scoreData?.PlayerNumber ?? 0;
            networkGameState.RegisterPlayer(clientId, scorePlayerId, playerName,
                scoreNumber, BotDirector.IsBot(clientId), ClubSettings.For(scorePlayerId, scoreNumber));

            // Por equipos se arranca en la mitad propia, mirando al arco rival. Un reconectado
            // vuelve donde estaba.
            bool resumed = lateJoin && SessionManager<SessionPlayerData>.Instance.GetPlayerData(clientId) is { HasCharacterSpawned: true };
            if (networkGameState.IsTeamMode && !resumed)
            {
                var teamPoint = PickTeamSpawn(networkGameState.TeamOf(clientId), null);
                if (teamPoint.HasValue) physicsTransform.SetPositionAndRotation(teamPoint.Value.position, teamPoint.Value.rotation);
            }

            // spawn player character
            NetworkServer.Spawn(newPlayer, conn);

            // If this "player" is a bot, give its avatar a brain. A no-op for humans — their
            // avatar is driven by their own ClientInputSender. Done after the spawn so the brain
            // starts on an object that already has a netId to attack with.
            BotDirector.TryAttachBrain(clientId, newPlayerCharacter);

            // La ropa comprada, en todos los modos. Despues del spawn: SetOutfit escribe SyncVars.
            ServerWardrobe.Dress(newPlayerCharacter, scorePlayerId, BotDirector.IsBot(clientId), networkGameState.Mode);
        }

        void OnLifeStateChangedEventMessage(LifeStateChangedEventMessage message)
        {
            switch (message.CharacterType)
            {
                case CharacterTypeEnum.Tank:
                case CharacterTypeEnum.Archer:
                case CharacterTypeEnum.Mage:
                case CharacterTypeEnum.Rogue:
                    if (message.NewLifeState != LifeState.Fainted)
                        break;

                    // Extraccion: una sola vida. El que cae suelta el bolso y no vuelve.
                    if (m_ExtractionDirector != null)
                    {
                        m_ExtractionDirector.OnPlayerDown(message.VictimClientId);
                        break;
                    }

                    StartCoroutine(CoroRespawnPlayer(message.VictimClientId));
                    break;
                case CharacterTypeEnum.ImpBoss:
                case CharacterTypeEnum.Imp:
                case CharacterTypeEnum.VandalImp:
                    // NPC deaths don't affect match flow in deathmatch
                    break;
            }
        }

        IEnumerator CoroRespawnPlayer(ulong clientId)
        {
            yield return new WaitForSeconds(k_RespawnDelay);

            var sc = PlayerServerCharacter.GetPlayerServerCharacter(clientId);
            if (sc == null || sc.LifeState != LifeState.Fainted) yield break;

            // Don't respawn into the endgame — the match is over, the table is up.
            if (m_MatchEnded) yield break;

            var spawnPoint = PickSafestSpawnPoint(sc);
            if (spawnPoint != null)
            {
                sc.physicsWrapper.Transform.SetPositionAndRotation(spawnPoint.position, spawnPoint.rotation);
            }
            sc.Revive(null, sc.MaxHitPoints);
            sc.SetInvulnerable(k_RespawnInvulnerability);
        }

        /// <summary>
        /// Picks the spawn point that is furthest from the nearest living opponent — i.e. maximises
        /// the minimum distance to anyone who could shoot you the moment you appear. La eleccion en
        /// si esta en <see cref="SpawnPointPicker"/>, que es pura; aca solo se juntan las posiciones.
        /// </summary>
        Transform PickSafestSpawnPoint(ServerCharacter respawning)
        {
            if (networkGameState.IsTeamMode)
            {
                var teamPoint = PickTeamSpawn(networkGameState.TeamOf(respawning.OwnerClientId), respawning);
                if (teamPoint.HasValue)
                {
                    m_TeamSpawn.SetPositionAndRotation(teamPoint.Value.position, teamPoint.Value.rotation);
                    return m_TeamSpawn;
                }
            }

            m_UsableSpawnPoints.Clear();
            m_UsableSpawnPositions.Clear();
            foreach (var candidate in m_PlayerSpawnPoints)
            {
                if (candidate == null) continue;
                m_UsableSpawnPoints.Add(candidate);
                m_UsableSpawnPositions.Add(candidate.position);
            }

            m_LivingOpponentPositions.Clear();
            foreach (var other in PlayerServerCharacter.GetPlayerServerCharacters())
            {
                if (other == null || other == respawning) continue;
                if (other.LifeState != LifeState.Alive) continue;
                if (other.physicsWrapper == null) continue;
                m_LivingOpponentPositions.Add(other.physicsWrapper.Transform.position);
            }

            int index = SpawnPointPicker.PickSafest(m_UsableSpawnPositions, m_LivingOpponentPositions);
            if (index >= 0)
            {
                return m_UsableSpawnPoints[index];
            }

            // Nobody alive to hide from (or no usable points): any point will do.
            return m_PlayerSpawnPoints.Length > 0
                ? m_PlayerSpawnPoints[Random.Range(0, m_PlayerSpawnPoints.Length)]
                : null;
        }

        /// <summary>Punto de aparicion armado para un equipo (un Transform suelto, reusado).</summary>
        Transform m_TeamSpawn;

        /// <summary>
        /// Futbol: un punto de aparicion en la mitad de <paramref name="team"/>, lejos de los
        /// rivales vivos y de quien ya este parado ahi, mirando al arco que ataca.
        /// </summary>
        (Vector3 position, Quaternion rotation)? PickTeamSpawn(byte team, ServerCharacter respawning)
        {
            if (team == FootballTeams.None || !networkGameState.PitchReady) return null;
            if (m_TeamSpawn == null)
            {
                m_TeamSpawn = new GameObject("AparicionDeEquipo").transform;
                m_TeamSpawn.SetParent(transform, false);
            }

            var goalA = networkGameState.GoalA;
            var goalB = networkGameState.GoalB;

            m_UsableSpawnPoints.Clear();
            m_UsableSpawnPositions.Clear();
            foreach (var candidate in m_PlayerSpawnPoints)
            {
                if (candidate == null || !FootballTeams.InOwnHalf(team, candidate.position, goalA, goalB)) continue;
                m_UsableSpawnPoints.Add(candidate);
                m_UsableSpawnPositions.Add(candidate.position);
            }

            if (m_UsableSpawnPoints.Count == 0) return null;

            // Rivales vivos y, ademas, cualquiera parado encima: dos que aparecen en el mismo
            // punto se traban. El que vuelve no se cuenta a si mismo.
            m_LivingOpponentPositions.Clear();
            foreach (var other in PlayerServerCharacter.GetPlayerServerCharacters())
            {
                if (other == null || other == respawning || other.physicsWrapper == null) continue;
                if (other.LifeState != LifeState.Alive) continue;
                m_LivingOpponentPositions.Add(other.physicsWrapper.Transform.position);
            }

            int index = SpawnPointPicker.PickSafest(m_UsableSpawnPositions, m_LivingOpponentPositions);
            if (index < 0) index = Random.Range(0, m_UsableSpawnPoints.Count);

            var position = m_UsableSpawnPoints[index].position;
            var toGoal = FootballLogic.Flat(FootballTeams.TargetGoal(team, goalA, goalB) - position);
            var rotation = toGoal.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(toGoal) : m_UsableSpawnPoints[index].rotation;
            return (position, rotation);
        }

        IEnumerator CoroGameOver(float wait)
        {
            m_PersistentGameState.SetWinState(WinState.Win);

            // Antes de armar la tabla: el que seguia adentro de la incursion pierde lo que llevaba.
            if (m_ExtractionDirector != null)
            {
                m_ExtractionDirector.FinalizeRaid();
            }

            // Lo que gano cada equipo, al dia antes de ordenar la tabla final.
            networkGameState.RefreshTeamScores();

            // build sorted scoreboard and persist it for the PostGame scene
            var sorted = new List<ScoreEntry>(networkGameState.Scores.Count);
            for (int i = 0; i < networkGameState.Scores.Count; i++)
                sorted.Add(networkGameState.Scores[i]);
            sorted.Sort(ScoreEntry.CompareForRanking);
            m_PersistentGameState.SetFinalScoreboard(sorted);

            yield return new WaitForSeconds(wait);

            FindAnyObjectByType<DedicatedServerBootstrapper>()?.OnMatchEnded();
            SceneLoaderWrapper.Instance.LoadScene("PostGame", useNetworkSceneManager: true);
        }
    }
}
