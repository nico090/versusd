"""Request/response models.

Field names MUST match the Unity client's [Serializable] DTOs in
Assets/Scripts/MasterServer/MasterServerModels.cs, because the client
deserializes with JsonUtility (no name remapping).
"""

from pydantic import BaseModel, Field


# ── Auth ────────────────────────────────────────────────────────────────────


class AuthRequest(BaseModel):
    username: str = Field(min_length=1, max_length=32)
    password: str = Field(min_length=1, max_length=128)


class TokenResponse(BaseModel):
    access_token: str
    token_type: str = "bearer"
    player_id: str
    username: str


# ── Lobby ───────────────────────────────────────────────────────────────────


class CreateLobbyRequest(BaseModel):
    name: str = Field(min_length=1, max_length=64)
    host_ip: str
    host_port: int
    max_players: int = 8
    is_private: bool = False
    # Extension over the current Unity DTO; optional password for private lobbies.
    password: str | None = None


class CreateDedicatedLobbyRequest(BaseModel):
    name: str = Field(min_length=1, max_length=64)
    max_players: int = 8
    is_private: bool = False
    password: str | None = None


class CreateRelayLobbyRequest(BaseModel):
    name: str = Field(min_length=1, max_length=64)
    # The LRM relay serverId the host obtained after connecting to the relay.
    relay_server_id: str = Field(min_length=1, max_length=128)
    max_players: int = 8
    is_private: bool = False
    password: str | None = None


class LobbyResponse(BaseModel):
    session_id: str
    name: str
    host_player_id: str
    host_ip: str
    host_port: int
    max_players: int
    current_players: int
    is_private: bool
    is_dedicated: bool = False
    is_relay: bool = False
    relay_server_id: str | None = None


class LobbyListResponse(BaseModel):
    # Wrapped in an object (not a bare array) because the Unity client
    # deserializes with JsonUtility, which can't parse a top-level JSON array.
    lobbies: list[LobbyResponse]


class JoinLobbyRequest(BaseModel):
    # Optional; required only when joining a private lobby.
    password: str | None = None


class JoinResponse(BaseModel):
    session_id: str
    host_ip: str
    host_port: int
    join_token: str
    # For relay lobbies the client connects via this LRM serverId instead of
    # host_ip/host_port (which are empty/0 for relay). Null for dedicated/P2P.
    is_relay: bool = False
    relay_server_id: str | None = None


# ── Servers ─────────────────────────────────────────────────────────────────


class RegisterServerRequest(BaseModel):
    ip: str
    port: int
    max_players: int = 8


class ServerResponse(BaseModel):
    server_id: str
    ip: str
    port: int
    current_players: int
    max_players: int


class ServerAllocationResponse(BaseModel):
    allocated: bool
    session_id: str | None = None
    lobby_name: str | None = None
    max_players: int = 8


class ValidateJoinTokenRequest(BaseModel):
    join_token: str
    session_id: str | None = None
    # When False the token is only checked ("peeked"), not consumed, so a client
    # rejected by a later gameplay gate (capacity / build-type) can reconnect with
    # the same token. The game server consumes it (consume=True) once the player
    # actually passes approval and is seated.
    consume: bool = True


class ValidateJoinTokenResponse(BaseModel):
    valid: bool
    player_id: str | None = None
    session_id: str | None = None


# ── Stats ───────────────────────────────────────────────────────────────────


class MatchResultRequest(BaseModel):
    # Every listed player gets games_played += 1; the winner also games_won += 1.
    player_ids: list[str]
    winner_player_id: str | None = None


class StatsResponse(BaseModel):
    player_id: str
    username: str
    games_played: int
    games_won: int


# ── Progresion del modo extraccion ────────────────────────────────────────────


class CatalogItem(BaseModel):
    id: str
    name: str
    description: str
    price: int
    icon: str


class GarmentItem(BaseModel):
    id: str
    name: str
    description: str
    price: int
    icon: str
    slot: str


class OutfitSlot(BaseModel):
    slot: str
    # "" si no hay nada puesto: JsonUtility de Unity no distingue null de vacio.
    item: str


class RankInfo(BaseModel):
    name: str
    respeto: int
    next_name: str | None = None
    next_at: int | None = None


class ExtractionStats(BaseModel):
    raids: int = 0
    extractions: int = 0
    deaths: int = 0
    wins: int = 0
    kills: int = 0
    cash_extracted: int = 0
    best_haul: int = 0
    streak: int = 0
    best_streak: int = 0


class StashEntry(BaseModel):
    id: str
    count: int


class ProfileResponse(BaseModel):
    player_id: str
    username: str
    is_guest: bool
    guita: int
    rank: RankInfo
    stats: ExtractionStats
    # Lista y no diccionario: JsonUtility de Unity no lee diccionarios.
    stash: list[StashEntry]
    loadout: list[str]
    max_loadout: int
    catalog: list[CatalogItem]
    # Ropa: la que tiene (para siempre), la que lleva puesta y el catalogo.
    wardrobe: list[str] = []
    outfit: list[OutfitSlot] = []
    wardrobe_catalog: list[GarmentItem] = []
    # Armas: la elegida para la proxima incursion ("" = ninguna) y el catalogo. Las compradas
    # estan en ``stash``, como el equipo.
    weapon: str = ""
    weapon_catalog: list[CatalogItem] = []


class BuyRequest(BaseModel):
    item: str


class LoadoutRequest(BaseModel):
    items: list[str]


class OutfitRequest(BaseModel):
    slot: str
    # "" o null: sacarse lo que haya en esa ranura.
    item: str | None = None


class WeaponRequest(BaseModel):
    # "" o null: entrar sin arma.
    weapon: str | None = None


class OutfitsRequest(BaseModel):
    player_ids: list[str]


class PlayerOutfit(BaseModel):
    player_id: str
    # En el orden de las ranuras (cabeza, torso, piernas, calzado); "" donde no hay nada.
    items: list[str]


class OutfitsResponse(BaseModel):
    outfits: list[PlayerOutfit]


class RaidStartRequest(BaseModel):
    raid_id: str
    player_ids: list[str]


class PlayerLoadout(BaseModel):
    player_id: str
    items: list[str]
    # El arma con la que entra ("" = ninguna) y la ropa puesta, en el orden de las ranuras.
    weapon: str = ""
    outfit: list[str] = []


class RaidStartResponse(BaseModel):
    # Los objetos que entraron en juego, por jugador. Solo jugadores registrados. Lista y no
    # diccionario porque JsonUtility de Unity no lee diccionarios.
    loadouts: list[PlayerLoadout]


class MyRaidStartRequest(BaseModel):
    raid_id: str


class MyRaidResultRequest(BaseModel):
    raid_id: str
    extracted: bool
    cash: int = 0
    kills: int = 0
    won: bool = False


class RaidPlayerResult(BaseModel):
    player_id: str
    extracted: bool
    cash: int = 0
    kills: int = 0
    won: bool = False


class RaidResultRequest(BaseModel):
    raid_id: str
    results: list[RaidPlayerResult]


class LeaderboardEntry(BaseModel):
    username: str
    rank: str
    respeto: int
    extractions: int
    best_haul: int


class LeaderboardResponse(BaseModel):
    entries: list[LeaderboardEntry]
