using System;

namespace VersusD.MasterServer
{
    [Serializable]
    public class AuthRequest
    {
        public string username;
        public string password;
    }

    [Serializable]
    public class TokenResponse
    {
        public string access_token;
        public string token_type;
        public string player_id;
        public string username;
    }

    [Serializable]
    public class LobbyResponse
    {
        public string session_id;
        public string name;
        public string host_player_id;
        public string host_ip;
        public int host_port;
        public int max_players;
        public int current_players;
        public bool is_private;
        public bool is_dedicated;
        // Relay-hosted lobby: the host's PC runs the game, reached via the LRM relay
        // serverId below instead of host_ip/host_port.
        public bool is_relay;
        public string relay_server_id;
    }

    [Serializable]
    public class LobbyListResponse
    {
        public LobbyResponse[] lobbies;
    }

    [Serializable]
    public class JoinResponse
    {
        public string session_id;
        public string host_ip;
        public int host_port;
        public string join_token;
        // For relay lobbies connect via this LRM serverId instead of host_ip/host_port.
        public bool is_relay;
        public string relay_server_id;
    }

    [Serializable]
    public class CreateLobbyRequest
    {
        public string name;
        public string host_ip;
        public int host_port;
        public int max_players = 8;
        public bool is_private = false;
        // Optional; required by the server when is_private is true.
        public string password;
    }

    [Serializable]
    public class JoinLobbyRequest
    {
        // Optional; required only when joining a private lobby.
        public string password;
    }

    [Serializable]
    public class RegisterServerRequest
    {
        public string ip;
        public int port;
        public int max_players = 8;
    }

    [Serializable]
    public class RegisterServerResponse
    {
        public string server_id;
        public string ip;
        public int port;
    }

    [Serializable]
    public class CreateDedicatedLobbyRequest
    {
        public string name;
        public int max_players = 8;
        public bool is_private;
        public string password;
    }

    [Serializable]
    public class CreateRelayLobbyRequest
    {
        public string name;
        // The LRM relay serverId the host obtained after connecting to the relay.
        public string relay_server_id;
        public int max_players = 8;
        public bool is_private;
        public string password;
    }

    [Serializable]
    public class ValidateJoinTokenRequest
    {
        public string join_token;
        // Optional; when set the server checks the token belongs to this lobby.
        public string session_id;
        // False = peek (validate without consuming) so a client bounced by a later
        // gameplay gate can reconnect. True = consume the single-use token.
        public bool consume;
    }

    [Serializable]
    public class ValidateJoinTokenResponse
    {
        public bool valid;
        public string player_id;
        public string session_id;
    }

    // ── Stats ─────────────────────────────────────────────────────────────────

    [Serializable]
    public class MatchResultRequest
    {
        // Every listed player gets games_played += 1; the winner also games_won += 1.
        public string[] player_ids;
        public string winner_player_id;
    }

    [Serializable]
    public class StatsResponse
    {
        public string player_id;
        public string username;
        public int games_played;
        public int games_won;
    }

    [Serializable]
    public class ServerAllocationResponse
    {
        public bool allocated;
        public string session_id;
        public string lobby_name;
        public int max_players;
    }

    // ── Progresion de extraccion ──────────────────────────────────────────────

    [Serializable]
    public class CatalogItem
    {
        public string id;
        public string name;
        public string description;
        public int price;
        /// <summary>Nombre del icono de Tabler (p. ej. "medical-cross").</summary>
        public string icon;
    }

    [Serializable]
    public class RankInfo
    {
        public string name;
        public int respeto;
        public string next_name;
        public int next_at;
    }

    [Serializable]
    public class ExtractionStats
    {
        public int raids;
        public int extractions;
        public int deaths;
        public int wins;
        public int kills;
        public int cash_extracted;
        public int best_haul;
        public int streak;
        public int best_streak;
    }

    [Serializable]
    public class StashEntry
    {
        public string id;
        public int count;
    }

    [Serializable]
    public class ProfileResponse
    {
        public string player_id;
        public string username;
        public bool is_guest;
        public int guita;
        public RankInfo rank;
        public ExtractionStats stats;
        public StashEntry[] stash;
        public string[] loadout;
        public int max_loadout;
        public CatalogItem[] catalog;

        /// <summary>La ropa que tiene, para siempre.</summary>
        public string[] wardrobe;
        /// <summary>Lo que tiene puesto, una entrada por ranura ("" si no hay nada).</summary>
        public OutfitSlot[] outfit;
        public GarmentItem[] wardrobe_catalog;

        /// <summary>El arma elegida para la proxima incursion ("" = ninguna). Las compradas estan en el bolso.</summary>
        public string weapon;
        public CatalogItem[] weapon_catalog;
    }

    [Serializable]
    public class GarmentItem
    {
        public string id;
        public string name;
        public string description;
        public int price;
        public string icon;
        /// <summary>"cabeza", "torso", "piernas" o "calzado".</summary>
        public string slot;
    }

    [Serializable]
    public class OutfitSlot
    {
        public string slot;
        public string item;
    }

    [Serializable]
    public class OutfitRequest
    {
        public string slot;
        /// <summary>"" para sacarse lo que haya.</summary>
        public string item;
    }

    [Serializable]
    public class WeaponRequest
    {
        /// <summary>"" para entrar sin arma.</summary>
        public string weapon;
    }

    [Serializable]
    public class OutfitsRequest
    {
        public string[] player_ids;
    }

    [Serializable]
    public class PlayerOutfit
    {
        public string player_id;
        /// <summary>Una por ranura, en el orden de WardrobeSlot; "" donde no hay nada.</summary>
        public string[] items;
    }

    [Serializable]
    public class OutfitsResponse
    {
        public PlayerOutfit[] outfits;
    }

    [Serializable]
    public class BuyRequest
    {
        public string item;
    }

    [Serializable]
    public class LoadoutRequest
    {
        public string[] items;
    }

    [Serializable]
    public class RaidStartRequest
    {
        public string raid_id;
        public string[] player_ids;
    }

    [Serializable]
    public class PlayerLoadout
    {
        public string player_id;
        public string[] items;
        /// <summary>El arma con la que entra ("" = ninguna).</summary>
        public string weapon;
        public string[] outfit;
    }

    [Serializable]
    public class MyRaidStartRequest
    {
        public string raid_id;
    }

    [Serializable]
    public class MyRaidResultRequest
    {
        public string raid_id;
        public bool extracted;
        public int cash;
        public int kills;
        public bool won;
    }

    [Serializable]
    public class RaidStartResponse
    {
        public PlayerLoadout[] loadouts;
    }

    [Serializable]
    public class RaidPlayerResult
    {
        public string player_id;
        public bool extracted;
        public int cash;
        public int kills;
        public bool won;
    }

    [Serializable]
    public class RaidResultRequest
    {
        public string raid_id;
        public RaidPlayerResult[] results;
    }

    [Serializable]
    public class LeaderboardEntry
    {
        public string username;
        public string rank;
        public int respeto;
        public int extractions;
        public int best_haul;
    }

    [Serializable]
    public class LeaderboardResponse
    {
        public LeaderboardEntry[] entries;
    }
}
