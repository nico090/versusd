using System;
using System.Threading.Tasks;
using UnityEngine;

namespace VersusD.MasterServer
{
    /// <summary>
    /// High-level facade over the Master Server REST API.
    /// Replaces both AuthenticationServiceFacade and MultiplayerServicesFacade.
    /// Register as a singleton in your DI container (VContainer LifetimeScope).
    /// </summary>
    public class MasterServerFacade
    {
        readonly MasterServerClient m_Client;

        public bool IsAuthenticated => m_Client.IsAuthenticated;
        public string PlayerId => m_Client.PlayerId;
        public string Username => m_Client.Username;

        /// <summary>
        /// Entro como invitado (sin cuenta). Los invitados no guardan progreso: no tienen bolso,
        /// guita ni rango, y la UI no les ofrece nada de eso.
        /// </summary>
        public bool IsGuest { get; private set; }
        public string CurrentSessionId { get; private set; }
        public LobbyResponse CurrentLobby { get; private set; }
        public bool LastErrorWasServerUnavailable { get; private set; }

        /// <summary>Mirrors MasterServerConfig.enableDedicatedServers. When false the UI hides the
        /// "Dedicated server" option and every room is created via the relay.</summary>
        public bool EnableDedicatedServers { get; }

        /// <summary>
        /// Por ahora todas las salas van por relay: un contenedor de servidor dedicado por partida
        /// consume demasiado en el VPS (decision del 2026-12-11). Vive en codigo y no en el
        /// MasterServerConfig.asset, porque con Unity abierto editar el asset en disco no llega al
        /// build. Para volver a ofrecer servidores dedicados, poner esto en false.
        /// </summary>
        public const bool RelayOnly = true;

        /// <summary>The configured master-server base URL. Exposed so other systems (e.g.
        /// MirrorNetworkAuthenticator, which validates join tokens) can reuse the single
        /// configured address instead of carrying their own copy that can silently drift.</summary>
        public string BaseUrl { get; }

        public event Action<string> OnError;

        public MasterServerFacade(MasterServerConfig config)
        {
            string baseUrl = ResolveBaseUrl(config.baseUrl);
            m_Client = new MasterServerClient(baseUrl);
            EnableDedicatedServers = config.enableDedicatedServers && !RelayOnly;
            BaseUrl = baseUrl;
        }

        /// <summary>
        /// La direccion del master server, con una salida para el build de navegador: si la
        /// pagina se abrio con <c>?master=https://…</c>, se usa esa.
        /// </summary>
        /// <remarks>
        /// Existe porque una pagina servida por https no puede llamar a una API por http (el
        /// navegador lo bloquea como contenido mixto), y la direccion del asset suele ser la IP
        /// pelada del VPS. Asi el mismo build WebGL sirve para probar en local y para publicar,
        /// sin tocar <c>MasterServerConfig.asset</c> con el Editor abierto.
        /// </remarks>
        /// <summary>Clave de EditorPrefs del menu <c>Boss Room / Master Server / …</c>.</summary>
        public const string EditorOverrideKey = "VersusD.MasterUrlOverride";

        /// <summary>Lo que usa el Editor si nadie eligio nada en el menu.</summary>
        public const string EditorLocalDefault = "http://localhost:8001";

        /// <summary>Valor del menu para usar la direccion del asset.</summary>
        public const string EditorUseAsset = "asset";

        /// <summary>
        /// Para probar contra un master local sin tocar <c>MasterServerConfig.asset</c>: en el
        /// Editor, <c>localhost:8001</c> salvo que el menu <c>Boss Room / Master Server</c> elija
        /// el del asset (desde la misma PC la IP publica no responde: el router no hace NAT
        /// loopback); en un build de PC, el
        /// argumento <c>-master http://…</c> o la variable <c>VERSUSD_MASTER_URL</c>. Null si no
        /// hay ninguno, y entonces manda el asset.
        /// </summary>
        static string LocalOverride()
        {
#if UNITY_EDITOR
            string fromEditor = UnityEditor.EditorPrefs.GetString(EditorOverrideKey, EditorLocalDefault);
            if (IsHttp(fromEditor)) return Announce(fromEditor, "el Editor (Boss Room / Master Server)");
            if (fromEditor == EditorUseAsset) return null;
#endif
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-master" && IsHttp(args[i + 1])) return Announce(args[i + 1], "-master");
            }

            string fromEnv = Environment.GetEnvironmentVariable("VERSUSD_MASTER_URL");
            return IsHttp(fromEnv) ? Announce(fromEnv, "VERSUSD_MASTER_URL") : null;
        }

        static bool IsHttp(string value) =>
            !string.IsNullOrEmpty(value) &&
            (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
             value.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

        static string Announce(string url, string source)
        {
            Debug.Log($"[MasterServer] Direccion tomada de {source}: {url}");
            return url.Trim();
        }

        static string ResolveBaseUrl(string configured)
        {
            if (Application.platform != RuntimePlatform.WebGLPlayer)
            {
                return LocalOverride() ?? configured;
            }

            string page = Application.absoluteURL ?? string.Empty;
            int query = page.IndexOf('?');
            if (query < 0)
            {
                return configured;
            }

            foreach (var pair in page.Substring(query + 1).Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0 || pair.Substring(0, eq) != "master") continue;

                string value = Uri.UnescapeDataString(pair.Substring(eq + 1)).Trim();
                if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    Debug.Log($"[MasterServer] Direccion tomada de la pagina: {value}");
                    return value;
                }
            }

            return configured;
        }

        /// <summary>Set the dedicated-server shared secret used for privileged endpoints
        /// (/servers/*, /stats/match-result). Called only by the dedicated server process.</summary>
        public void SetServerSecret(string secret) => m_Client.SetServerSecret(secret);

        // ── Auth ──────────────────────────────────────────────────────────────

        public async Task<bool> LoginAnonymouslyAsync()
        {
            try
            {
                var response = await m_Client.GuestLoginAsync();
                m_Client.SetToken(response.access_token, response.player_id, response.username);
                IsGuest = true;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Guest login failed: {e.Message}");
                OnError?.Invoke(e.Message);
                return false;
            }
        }

        public async Task<bool> LoginAsync(string username, string password)
        {
            try
            {
                var response = await m_Client.LoginAsync(username, password);
                m_Client.SetToken(response.access_token, response.player_id, response.username);
                IsGuest = false;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Login failed: {e.Message}");
                OnError?.Invoke(e.Message);
                return false;
            }
        }

        public async Task<bool> RegisterAsync(string username, string password)
        {
            try
            {
                var response = await m_Client.RegisterAsync(username, password);
                m_Client.SetToken(response.access_token, response.player_id, response.username);
                IsGuest = false;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Register failed: {e.Message}");
                OnError?.Invoke(e.Message);
                return false;
            }
        }

        // ── Lobby ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the lobby list on success, an empty array when there are no rooms,
        /// or null when the server could not be reached (to distinguish from "genuinely empty").
        /// </summary>
        public async Task<LobbyResponse[]> QueryLobbiesAsync()
        {
            try
            {
                return await m_Client.GetLobbiesAsync();
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Query lobbies failed: {e.Message}");
                OnError?.Invoke(e.Message);
                return null; // null = server unreachable; [] = connected but no rooms
            }
        }

        /// <summary>Creates a lobby and registers the host's KCP endpoint with the Master Server.</summary>
        public async Task<LobbyResponse> CreateLobbyAsync(string name, string hostIp, int hostPort, int maxPlayers = 8, bool isPrivate = false, string password = null)
        {
            try
            {
                var lobby = await m_Client.CreateLobbyAsync(new CreateLobbyRequest
                {
                    name = name,
                    host_ip = hostIp,
                    host_port = hostPort,
                    max_players = maxPlayers,
                    is_private = isPrivate,
                    password = password,
                });
                CurrentLobby = lobby;
                CurrentSessionId = lobby.session_id;
                _ = HeartbeatLoopAsync(lobby.session_id);
                return lobby;
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Create lobby failed: {e.Message}");
                OnError?.Invoke(e.Message);
                return null;
            }
        }

        /// <summary>Registers a relay-hosted lobby (player hosts, VPS relay forwards). The host must
        /// already be connected to the LRM relay and have obtained its serverId. Starts the heartbeat
        /// like a normal lobby. Returns null on failure (e.g. duplicate name).</summary>
        public async Task<LobbyResponse> CreateRelayLobbyAsync(string name, string relayServerId, int maxPlayers = 8, bool isPrivate = false, string password = null)
        {
            try
            {
                var lobby = await m_Client.CreateRelayLobbyAsync(new CreateRelayLobbyRequest
                {
                    name = string.IsNullOrEmpty(name) ? "Room" : name,
                    relay_server_id = relayServerId,
                    max_players = maxPlayers,
                    is_private = isPrivate,
                    password = password,
                });
                CurrentLobby = lobby;
                CurrentSessionId = lobby.session_id;
                _ = HeartbeatLoopAsync(lobby.session_id);
                return lobby;
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Create relay lobby failed: {e.Message}");
                OnError?.Invoke(e.Message);
                return null;
            }
        }

        /// <summary>Joins a lobby. Returns connection info including the join_token for the game server auth.
        /// Pass the password for private lobbies.</summary>
        public async Task<JoinResponse> JoinLobbyAsync(string sessionId, string password = null)
        {
            try
            {
                var join = await m_Client.JoinLobbyAsync(sessionId, password);
                CurrentSessionId = sessionId;
                return join;
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Join lobby failed: {e.Message}");
                OnError?.Invoke(e.Message);
                return null;
            }
        }

        public async Task LeaveLobbyAsync()
        {
            if (string.IsNullOrEmpty(CurrentSessionId)) return;
            try
            {
                await m_Client.LeaveLobbyAsync(CurrentSessionId);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MasterServer] Leave lobby failed: {e.Message}");
            }
            finally
            {
                CurrentSessionId = null;
                CurrentLobby = null;
            }
        }

        // ── Host lobby heartbeat ──────────────────────────────────────────────

        bool m_StopHeartbeat;

        async Task HeartbeatLoopAsync(string sessionId)
        {
            m_StopHeartbeat = false;
            while (!m_StopHeartbeat)
            {
                await Task.Delay(TimeSpan.FromSeconds(15));
                if (m_StopHeartbeat) break;
                try
                {
                    await m_Client.LobbyHeartbeatAsync(sessionId);
                }
                catch
                {
                    // heartbeat failure is non-fatal; lobby TTL will clean it up
                }
            }
        }

        public void StopHeartbeat() => m_StopHeartbeat = true;

        // ── Dedicated server registration ─────────────────────────────────────

        public async Task<RegisterServerResponse> RegisterDedicatedServerAsync(string ip, int port, int maxPlayers = 8)
        {
            try
            {
                return await m_Client.RegisterServerAsync(new RegisterServerRequest
                {
                    ip = ip,
                    port = port,
                    max_players = maxPlayers,
                });
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Server registration failed: {e.Message}");
                return null;
            }
        }

        public async Task ServerHeartbeatAsync(string serverId)
        {
            try
            {
                await m_Client.ServerHeartbeatAsync(serverId);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MasterServer] Server heartbeat failed: {e.Message}");
            }
        }

        public async Task ServerUnregisterAsync(string serverId)
        {
            try
            {
                await m_Client.ServerUnregisterAsync(serverId);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MasterServer] Server unregister failed: {e.Message}");
            }
        }

        public async Task<ServerAllocationResponse> GetServerAllocationAsync(string serverId)
        {
            try
            {
                return await m_Client.GetServerAllocationAsync(serverId);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MasterServer] Allocation poll failed: {e.Message}");
                return null;
            }
        }

        public async Task LobbyHeartbeatAsync(string sessionId)
        {
            try { await m_Client.LobbyHeartbeatAsync(sessionId); }
            catch { /* non-fatal */ }
        }

        /// <summary>Creates a lobby on an available dedicated VPS server.
        /// Returns null and sets LastErrorWasServerUnavailable=true when the VPS is at capacity.</summary>
        public async Task<LobbyResponse> CreateDedicatedLobbyAsync(string name, int maxPlayers = 8, bool isPrivate = false, string password = null)
        {
            LastErrorWasServerUnavailable = false;
            try
            {
                var lobby = await m_Client.CreateDedicatedLobbyAsync(new CreateDedicatedLobbyRequest
                {
                    name = string.IsNullOrEmpty(name) ? "Room" : name,
                    max_players = maxPlayers,
                    is_private = isPrivate,
                    password = password,
                });
                CurrentLobby = lobby;
                CurrentSessionId = lobby?.session_id;
                if (lobby != null) _ = HeartbeatLoopAsync(lobby.session_id);
                return lobby;
            }
            catch (Exception e)
            {
                LastErrorWasServerUnavailable = e.Message.Contains("SERVER_UNAVAILABLE") || e.Message.Contains("503");
                if (!LastErrorWasServerUnavailable)
                {
                    Debug.LogError($"[MasterServer] Create dedicated lobby failed: {e.Message}");
                    OnError?.Invoke(e.Message);
                }
                return null;
            }
        }

        // ── Stats ─────────────────────────────────────────────────────────────

        /// <summary>Reports a finished match: every player gets +1 played, the winner +1 won.</summary>
        public async Task SubmitMatchResultAsync(string[] playerIds, string winnerPlayerId)
        {
            try
            {
                await m_Client.SubmitMatchResultAsync(new MatchResultRequest
                {
                    player_ids = playerIds,
                    winner_player_id = winnerPlayerId,
                });
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Submit match result failed: {e.Message}");
                OnError?.Invoke(e.Message);
            }
        }

        /// <summary>Fetches a player's lifetime stats. Returns null on failure.</summary>
        public async Task<StatsResponse> GetStatsAsync(string playerId)
        {
            try
            {
                return await m_Client.GetStatsAsync(playerId);
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Get stats failed: {e.Message}");
                OnError?.Invoke(e.Message);
                return null;
            }
        }

        // ── Progresion de extraccion ──────────────────────────────────────────

        /// <summary>El ultimo error de las llamadas de perfil, para mostrarlo tal cual ("No te alcanza la guita.").</summary>
        public string LastProfileError { get; private set; }

        public Task<ProfileResponse> GetProfileAsync() => Guard(() => m_Client.GetProfileAsync(), "Get profile");

        public Task<ProfileResponse> BuyAsync(string item) => Guard(() => m_Client.BuyAsync(item), "Buy");

        public Task<ProfileResponse> SetLoadoutAsync(string[] items) =>
            Guard(() => m_Client.SetLoadoutAsync(items ?? Array.Empty<string>()), "Set loadout");

        public Task<ProfileResponse> BuyGarmentAsync(string item) =>
            Guard(() => m_Client.BuyGarmentAsync(item), "Buy garment");

        /// <summary>Ponerse <paramref name="item"/> en <paramref name="slot"/>; null o "" para sacarse lo que haya.</summary>
        public Task<ProfileResponse> SetOutfitAsync(string slot, string item) =>
            Guard(() => m_Client.SetOutfitAsync(slot, item), "Set outfit");

        /// <summary>El arma para la proxima incursion; null o "" para entrar sin arma.</summary>
        public Task<ProfileResponse> SetWeaponAsync(string weapon) =>
            Guard(() => m_Client.SetWeaponAsync(weapon), "Set weapon");

        /// <summary>Servidor dedicado: la ropa puesta de cada jugador logueado. Null si fallo.</summary>
        public Task<OutfitsResponse> GetOutfitsAsync(string[] playerIds) =>
            Guard(() => m_Client.GetOutfitsAsync(playerIds), "Outfits");

        public Task<LeaderboardResponse> GetLeaderboardAsync(int limit = 10) =>
            Guard(() => m_Client.GetLeaderboardAsync(limit), "Leaderboard");

        /// <summary>Partida por relay: arranca la incursion de este jugador. Null si fallo (ver LastProfileError).</summary>
        public Task<PlayerLoadout> MyRaidStartAsync(string raidId) =>
            Guard(() => m_Client.MyRaidStartAsync(raidId), "My raid start");

        /// <summary>Partida por relay: cierra la incursion de este jugador. Null si fallo.</summary>
        public Task<ProfileResponse> MyRaidResultAsync(MyRaidResultRequest req) =>
            Guard(() => m_Client.MyRaidResultAsync(req), "My raid result");

        /// <summary>Servidor dedicado: el equipo que entro en juego, por jugador. Null si fallo.</summary>
        public Task<RaidStartResponse> RaidStartAsync(string raidId, string[] playerIds) =>
            Guard(() => m_Client.RaidStartAsync(new RaidStartRequest { raid_id = raidId, player_ids = playerIds }), "Raid start");

        /// <summary>Servidor dedicado: reporta como termino cada uno.</summary>
        public async Task RaidResultAsync(string raidId, RaidPlayerResult[] results)
        {
            try
            {
                await m_Client.RaidResultAsync(new RaidResultRequest { raid_id = raidId, results = results });
            }
            catch (Exception e)
            {
                Debug.LogError($"[MasterServer] Raid result failed: {e.Message}");
                OnError?.Invoke(e.Message);
            }
        }

        async Task<T> Guard<T>(Func<Task<T>> call, string what) where T : class
        {
            try
            {
                LastProfileError = null;
                return await call();
            }
            catch (Exception e)
            {
                LastProfileError = ExtractDetail(e.Message);
                Debug.LogWarning($"[MasterServer] {what} failed: {e.Message}");
                return null;
            }
        }

        /// <summary>De "HTTP 409: {"detail":"No te alcanza la guita."}" saca el texto para el jugador.</summary>
        static string ExtractDetail(string message)
        {
            const string key = "\"detail\":\"";
            int start = message.IndexOf(key, StringComparison.Ordinal);
            if (start < 0) return "No se pudo conectar con el servidor.";
            start += key.Length;
            int end = message.IndexOf('"', start);
            return end > start ? message.Substring(start, end - start) : message.Substring(start);
        }
    }
}
