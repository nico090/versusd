"""El perfil de extraccion: bolso, kiosco, equipo elegido, y las incursiones que reporta el servidor.

Lo que mueve guita o equipo por una partida se reporta de dos maneras:

- ``raid-start`` / ``raid-result``: un servidor dedicado con el secreto compartido, por todos los
  jugadores de la partida. Es la via sin trampa posible.
- ``me/raid-start`` / ``me/raid-result``: una partida por relay (P2P), donde no hay arbitro. Cada
  jugador reporta solo la suya con su sesion, y el master aplica topes (``progression.P2P_*``).

Los invitados no progresan (su cuenta se borra sola).
"""

import time

from fastapi import APIRouter, Depends, HTTPException, Query, status
from pymongo.database import Database

from .. import progression as prog
from ..database import get_db
from ..models import User
from ..schemas import (
    BuyRequest,
    CatalogItem,
    ExtractionStats,
    LeaderboardEntry,
    LeaderboardResponse,
    GarmentItem,
    LoadoutRequest,
    MyRaidResultRequest,
    MyRaidStartRequest,
    OutfitRequest,
    OutfitSlot,
    OutfitsRequest,
    OutfitsResponse,
    PlayerOutfit,
    WeaponRequest,
    PlayerLoadout,
    ProfileResponse,
    RaidResultRequest,
    RaidStartRequest,
    RaidStartResponse,
    RankInfo,
    StashEntry,
)
from ..security import get_current_user, require_server

router = APIRouter(prefix="/profile", tags=["profile"])


def _load(db: Database, player_id: str) -> dict:
    doc = db.profiles.find_one({"_id": player_id})
    return doc if doc is not None else prog.empty_profile(player_id)


def _save(db: Database, profile: dict) -> None:
    db.profiles.replace_one({"_id": profile["_id"]}, profile, upsert=True)


def _response(user: User, profile: dict) -> ProfileResponse:
    stats = {k: profile.get("stats", {}).get(k, 0) for k in prog.STAT_KEYS}
    return ProfileResponse(
        player_id=user.player_id,
        username=user.username,
        is_guest=user.is_guest,
        guita=profile.get("guita", 0),
        rank=RankInfo(**prog.rank_for(profile.get("respeto", 0))),
        stats=ExtractionStats(**stats),
        stash=[StashEntry(id=k, count=v) for k, v in sorted(profile.get("stash", {}).items()) if v > 0],
        loadout=profile.get("loadout", []),
        max_loadout=prog.MAX_LOADOUT,
        catalog=[CatalogItem(**vars(i)) for i in prog.CATALOG.values()],
        wardrobe=list(profile.get("wardrobe", [])),
        outfit=[OutfitSlot(slot=slot, item=item) for slot, item in zip(prog.SLOTS, prog.outfit_ids(profile))],
        wardrobe_catalog=[GarmentItem(**vars(g)) for g in prog.WARDROBE.values()],
        weapon=profile.get("weapon") or "",
        weapon_catalog=[CatalogItem(**vars(w)) for w in prog.WEAPONS.values()],
    )


def _require_registered(user: User) -> None:
    if user.is_guest:
        raise HTTPException(
            status_code=status.HTTP_403_FORBIDDEN,
            detail="Registrate para guardar tu progreso.",
        )


@router.get("/me", response_model=ProfileResponse)
def get_my_profile(user: User = Depends(get_current_user), db: Database = Depends(get_db)):
    return _response(user, _load(db, user.player_id))


@router.post("/me/buy", response_model=ProfileResponse)
def buy(body: BuyRequest, user: User = Depends(get_current_user), db: Database = Depends(get_db)):
    _require_registered(user)
    # El equipo y las armas se compran igual: van al bolso, de a uno.
    item = prog.CATALOG.get(body.item) or prog.WEAPONS.get(body.item)
    if item is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="No existe ese objeto.")

    # Atomico: solo descuenta si alcanza, asi dos compras a la vez no dejan la guita en negativo.
    profile = _load(db, user.player_id)
    if profile.get("guita", 0) < item.price:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="No te alcanza la guita.")
    if db.profiles.find_one({"_id": user.player_id}) is None:
        _save(db, profile)
    result = db.profiles.update_one(
        {"_id": user.player_id, "guita": {"$gte": item.price}},
        {"$inc": {"guita": -item.price, f"stash.{item.id}": 1}},
    )
    if result.modified_count == 0:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="No te alcanza la guita.")
    return _response(user, _load(db, user.player_id))


@router.put("/me/loadout", response_model=ProfileResponse)
def set_loadout(body: LoadoutRequest, user: User = Depends(get_current_user), db: Database = Depends(get_db)):
    _require_registered(user)
    profile = _load(db, user.player_id)
    error = prog.validate_loadout(body.items, profile.get("stash", {}))
    if error:
        raise HTTPException(status_code=status.HTTP_400_BAD_REQUEST, detail=error)
    profile["loadout"] = list(body.items)
    _save(db, profile)
    return _response(user, profile)


@router.post("/me/wardrobe/buy", response_model=ProfileResponse)
def buy_garment(body: BuyRequest, user: User = Depends(get_current_user), db: Database = Depends(get_db)):
    """Compra una prenda. Es para siempre, asi que no se puede comprar dos veces."""
    _require_registered(user)
    garment = prog.WARDROBE.get(body.item)
    if garment is None:
        raise HTTPException(status_code=status.HTTP_404_NOT_FOUND, detail="No existe esa prenda.")

    profile = _load(db, user.player_id)
    if garment.id in profile.get("wardrobe", []):
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Ya la tenés.")
    if profile.get("guita", 0) < garment.price:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="No te alcanza la guita.")
    if db.profiles.find_one({"_id": user.player_id}) is None:
        _save(db, profile)
    # Atomico, como la compra del kiosco: solo si alcanza y si todavia no la tiene.
    result = db.profiles.update_one(
        {"_id": user.player_id, "guita": {"$gte": garment.price}, "wardrobe": {"$ne": garment.id}},
        {"$inc": {"guita": -garment.price}, "$push": {"wardrobe": garment.id}},
    )
    if result.modified_count == 0:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="No se pudo comprar.")
    return _response(user, _load(db, user.player_id))


@router.put("/me/outfit", response_model=ProfileResponse)
def set_outfit(body: OutfitRequest, user: User = Depends(get_current_user), db: Database = Depends(get_db)):
    """Se pone (o se saca) una prenda. Vale en todos los modos: la ropa se ve siempre."""
    _require_registered(user)
    profile = _load(db, user.player_id)
    item = body.item or None
    error = prog.validate_outfit_change(body.slot, item, profile.get("wardrobe", []))
    if error:
        raise HTTPException(status_code=status.HTTP_400_BAD_REQUEST, detail=error)
    outfit = profile.get("outfit") or prog.empty_outfit()
    outfit[body.slot] = item
    profile["outfit"] = outfit
    _save(db, profile)
    return _response(user, profile)


@router.put("/me/weapon", response_model=ProfileResponse)
def set_weapon(body: WeaponRequest, user: User = Depends(get_current_user), db: Database = Depends(get_db)):
    """Elige el arma de la proxima incursion de extraccion (o ninguna)."""
    _require_registered(user)
    profile = _load(db, user.player_id)
    weapon = body.weapon or None
    error = prog.validate_weapon(weapon, profile.get("stash", {}))
    if error:
        raise HTTPException(status_code=status.HTTP_400_BAD_REQUEST, detail=error)
    profile["weapon"] = weapon
    _save(db, profile)
    return _response(user, profile)


@router.post("/outfits", response_model=OutfitsResponse, dependencies=[Depends(require_server)])
def outfits(body: OutfitsRequest, db: Database = Depends(get_db)):
    """La ropa puesta de cada jugador, para que el servidor la muestre en cualquier modo.

    La pide el servidor y no el cliente: en la extraccion la ropa da mejoras, y un cliente no
    puede anotarse una prenda que no compro. Los invitados y los desconocidos no vienen.
    """
    result: list[PlayerOutfit] = []
    for player_id in set(body.player_ids):
        user = db.users.find_one({"_id": player_id})
        if user is None or user.get("is_guest"):
            continue
        doc = db.profiles.find_one({"_id": player_id})
        if doc is None:
            continue
        result.append(PlayerOutfit(player_id=player_id, items=prog.outfit_ids(doc)))
    return OutfitsResponse(outfits=result)


@router.get("/leaderboard", response_model=LeaderboardResponse)
def leaderboard(
    limit: int = Query(default=10, ge=1, le=50),
    _user: User = Depends(get_current_user),
    db: Database = Depends(get_db),
):
    entries = []
    for doc in db.profiles.find().sort("respeto", -1).limit(limit):
        owner = db.users.find_one({"_id": doc["_id"]})
        if owner is None:
            continue
        stats = doc.get("stats", {})
        entries.append(LeaderboardEntry(
            username=owner["username"],
            rank=prog.rank_for(doc.get("respeto", 0))["name"],
            respeto=doc.get("respeto", 0),
            extractions=stats.get("extractions", 0),
            best_haul=stats.get("best_haul", 0),
        ))
    return LeaderboardResponse(entries=entries)


# ── Incursiones por relay: cada uno la suya ───────────────────────────────────────────────


@router.post("/me/raid-start", response_model=PlayerLoadout)
def my_raid_start(body: MyRaidStartRequest, user: User = Depends(get_current_user), db: Database = Depends(get_db)):
    """Arranca una incursion por relay para este jugador: su equipo y su arma salen del bolso.

    Idempotente por ``raid_id``. Una incursion por relay anterior que quedo abierta (se fue sin
    reportar) se cierra como caida: lo que llevaba se pierde, igual que si hubiera caido.
    """
    _require_registered(user)
    key = f"{body.raid_id}:{user.player_id}"
    existing = db.raids.find_one({"_id": key})
    if existing is not None:
        return PlayerLoadout(player_id=user.player_id, items=existing["items"],
                             weapon=existing.get("weapon") or "", outfit=existing.get("outfit", []))

    now = time.time()
    last = db.raids.find_one({"player_id": user.player_id, "p2p": True}, sort=[("started_at", -1)])
    wait = prog.p2p_start_wait(last["started_at"] if last else None, now)
    if wait > 0:
        raise HTTPException(status_code=status.HTTP_429_TOO_MANY_REQUESTS,
                            detail=f"Esperá {int(wait) + 1} s para otra incursión que cuente.")

    profile = _load(db, user.player_id)
    for stale in db.raids.find({"player_id": user.player_id, "p2p": True, "open": True}):
        db.raids.update_one({"_id": stale["_id"]}, {"$set": {"open": False}})
        prog.settle_raid(profile, stale["items"], False, 0, 0, False, weapon=stale.get("weapon"))

    items = prog.take_loadout(profile)
    profile["loadout"] = items
    weapon = prog.take_weapon(profile)
    outfit = prog.outfit_ids(profile)
    _save(db, profile)
    db.raids.insert_one({"_id": key, "raid_id": body.raid_id, "player_id": user.player_id, "items": items,
                         "weapon": weapon, "outfit": outfit, "open": True, "p2p": True, "started_at": now})
    return PlayerLoadout(player_id=user.player_id, items=items, weapon=weapon or "", outfit=outfit)


@router.post("/me/raid-result", response_model=ProfileResponse)
def my_raid_result(body: MyRaidResultRequest, user: User = Depends(get_current_user), db: Database = Depends(get_db)):
    """Cierra una incursion por relay de este jugador, con los topes de una partida sin arbitro."""
    _require_registered(user)
    key = f"{body.raid_id}:{user.player_id}"
    record = db.raids.find_one_and_update({"_id": key, "open": True, "p2p": True}, {"$set": {"open": False}})
    if record is None:
        raise HTTPException(status_code=status.HTTP_409_CONFLICT, detail="Esa incursión ya se cerró o no existe.")

    extracted, cash, kills, won = prog.clamp_p2p_result(
        body.extracted, body.cash, body.kills, body.won, record["started_at"], time.time())
    profile = _load(db, user.player_id)
    prog.settle_raid(profile, record["items"], extracted, cash, kills, won, weapon=record.get("weapon"))
    _save(db, profile)
    return _response(user, profile)


@router.post("/raid-start", response_model=RaidStartResponse, dependencies=[Depends(require_server)])
def raid_start(body: RaidStartRequest, db: Database = Depends(get_db)):
    """El servidor arranca una incursion: el equipo elegido de cada uno sale del bolso.

    Idempotente por (raid, jugador): si el servidor reintenta, devuelve lo mismo sin sacar dos
    veces.
    """
    loadouts: list[PlayerLoadout] = []
    for player_id in set(body.player_ids):
        key = f"{body.raid_id}:{player_id}"
        existing = db.raids.find_one({"_id": key})
        if existing is not None:
            loadouts.append(PlayerLoadout(player_id=player_id, items=existing["items"],
                                          weapon=existing.get("weapon") or "",
                                          outfit=existing.get("outfit", [])))
            continue

        user = db.users.find_one({"_id": player_id})
        if user is None or user.get("is_guest"):
            continue

        profile = _load(db, player_id)
        items = prog.take_loadout(profile)
        profile["loadout"] = items
        weapon = prog.take_weapon(profile)
        outfit = prog.outfit_ids(profile)
        _save(db, profile)
        db.raids.insert_one({"_id": key, "raid_id": body.raid_id, "player_id": player_id,
                             "items": items, "weapon": weapon, "outfit": outfit, "open": True})
        loadouts.append(PlayerLoadout(player_id=player_id, items=items, weapon=weapon or "", outfit=outfit))
    return RaidStartResponse(loadouts=loadouts)


@router.post("/raid-result", status_code=status.HTTP_204_NO_CONTENT, dependencies=[Depends(require_server)])
def raid_result(body: RaidResultRequest, db: Database = Depends(get_db)):
    """Cierra la incursion: el que salio guarda guita y equipo; el que cayo pierde lo que llevaba.

    Solo cuenta a quien tuvo raid-start, y una sola vez: un reintento no paga dos veces.
    """
    for result in body.results:
        key = f"{body.raid_id}:{result.player_id}"
        record = db.raids.find_one_and_update({"_id": key, "open": True}, {"$set": {"open": False}})
        if record is None:
            continue
        profile = _load(db, result.player_id)
        prog.settle_raid(profile, record["items"], result.extracted, result.cash, result.kills, result.won,
                         weapon=record.get("weapon"))
        _save(db, profile)
