"""Progresion del modo extraccion: el bolso, el kiosco, los rangos y las cuentas de una incursion.

Funciones puras sobre diccionarios, sin Mongo, para poder testearlas solas. Los routers
(``routers/profile.py``) leen el perfil, llaman a estas funciones y escriben el resultado.

La regla de fondo: lo que sacas por una salida es tuyo para siempre; lo que llevabas encima
cuando caiste se pierde, incluido el equipo con el que entraste.
"""

from dataclasses import dataclass

# Cuantos objetos del bolso se pueden llevar a una incursion.
MAX_LOADOUT = 2


@dataclass(frozen=True)
class Item:
    id: str
    name: str
    description: str
    price: int
    icon: str  # nombre de icono de Tabler, el mismo que usa el cliente


# Equipo que se compra con guita y se arriesga al entrar. Da ventaja en la pelea: por eso
# se pierde al caer. Los numeros los aplica el servidor dedicado (LoadoutRules en el cliente
# de Unity); aca solo viven el nombre, la descripcion y el precio.
CATALOG: dict[str, Item] = {
    item.id: item
    for item in (
        Item("botiquin", "Botiquín", "+25 % de vida máxima durante la incursión.", 300, "medical-cross"),
        Item("zapatillas", "Zapatillas nuevas", "+12 % de velocidad durante la incursión.", 250, "run"),
        Item("manopla", "Manopla", "+15 % de daño durante la incursión.", 400, "hand-stop"),
        Item("seguro", "El seguro", "Si caés, te quedás con la mitad de la guita que llevabas.", 350, "shield"),
    )
}

# ── Ropa ──────────────────────────────────────────────────────────────────────────────────
# Se compra una vez y es para siempre: no se pierde al caer. Se ve en todos los modos, pero sus
# mejoras solo cuentan en la extraccion; eso lo decide el servidor dedicado (WardrobeRules en
# Unity), no esto. Aca: nombre, ranura, precio. Los numeros de las mejoras viven en Unity.

SLOTS = ("cabeza", "torso", "piernas", "calzado")


@dataclass(frozen=True)
class Garment:
    id: str
    name: str
    description: str
    price: int
    icon: str
    slot: str


WARDROBE: dict[str, Garment] = {
    g.id: g
    for g in (
        Garment("gorro_lana", "Gorro de lana", "+5 % de vida máxima en la extracción.", 1500, "hat", "cabeza"),
        Garment("gorra_visera", "Gorra con visera", "Extraés un 10 % más rápido.", 1800, "baseball", "cabeza"),
        Garment("buzo_canguro", "Buzo canguro", "+6 % de vida máxima en la extracción.", 2200, "shirt", "torso"),
        Garment("campera_rompeviento", "Campera rompeviento", "Recibís un 6 % menos de daño en la extracción.", 2800, "jacket", "torso"),
        Garment("jogging", "Jogging", "+15 % de aguante para correr en la extracción.", 1600, "run", "piernas"),
        Garment("bermuda", "Bermuda", "+3 % de velocidad en la extracción.", 1400, "sun", "piernas"),
        Garment("botines", "Botines", "+4 % de velocidad en la extracción.", 2000, "shoe", "calzado"),
        Garment("ojotas", "Ojotas", "+20 % de aguante para correr en la extracción.", 1200, "beach", "calzado"),
    )
}


# ── Armas de fuego ────────────────────────────────────────────────────────────────────────
# Solo existen en la extraccion. Van al bolso como el equipo, se elige una para entrar, se pierde
# al caer y vuelve si sacas por una salida. No ocupan lugar del equipo (MAX_LOADOUT). El daño y
# la municion los aplica el servidor dedicado (WeaponRules en Unity).

@dataclass(frozen=True)
class Weapon:
    id: str
    name: str
    description: str
    price: int
    icon: str


WEAPONS: dict[str, Weapon] = {
    w.id: w
    for w in (
        Weapon("revolver", "Revólver", "Tiro a tiro, preciso. 12 balas. Solo en la extracción.", 450, "target"),
        Weapon("escopeta", "Escopeta", "Abanico corto que pega fuerte de cerca. 6 cartuchos. Solo en la extracción.", 600, "flame"),
        Weapon("bengalero", "Bengalero", "Tira bengalas que dejan fuego en el piso. 3 tiros. Solo en la extracción.", 550, "sparkles"),
    )
}


def empty_outfit() -> dict:
    return {slot: None for slot in SLOTS}


def validate_outfit_change(slot: str, item: str | None, owned: list[str]) -> str | None:
    """Que se pueda poner ``item`` en ``slot`` (``None`` es sacarse lo que haya). None si se puede."""
    if slot not in SLOTS:
        return f"No existe la ranura {slot}."
    if item is None:
        return None
    garment = WARDROBE.get(item)
    if garment is None:
        return f"No existe la prenda {item}."
    if garment.slot != slot:
        return f"{garment.name} no va en {slot}."
    if item not in owned:
        return f"No tenés {garment.name}."
    return None


def validate_weapon(weapon: str | None, stash: dict[str, int]) -> str | None:
    """Que se pueda elegir ``weapon`` para la proxima incursion (``None`` es ir sin arma)."""
    if weapon is None:
        return None
    if weapon not in WEAPONS:
        return f"No existe el arma {weapon}."
    if stash.get(weapon, 0) < 1:
        return f"No tenés {WEAPONS[weapon].name} en el bolso."
    return None


def take_weapon(profile: dict) -> str | None:
    """Saca del bolso el arma elegida, si sigue estando, y la devuelve: entra en juego."""
    weapon = profile.get("weapon")
    stash = profile.setdefault("stash", {})
    if weapon not in WEAPONS or stash.get(weapon, 0) < 1:
        profile["weapon"] = None
        return None
    stash[weapon] -= 1
    if stash[weapon] == 0:
        del stash[weapon]
    return weapon


def outfit_ids(profile: dict) -> list[str]:
    """Lo que tiene puesto, en el orden de SLOTS ("" donde no hay nada). Lista para JsonUtility."""
    outfit = profile.get("outfit") or {}
    return [outfit.get(slot) or "" for slot in SLOTS]


# (respeto minimo, nombre). Ordenados de menor a mayor.
RANKS: list[tuple[int, str]] = [
    (0, "Pibe"),
    (100, "Hincha"),
    (400, "Barra"),
    (1000, "Barra brava"),
    (2500, "Capo"),
]

STAT_KEYS = (
    "raids", "extractions", "deaths", "wins", "kills",
    "cash_extracted", "best_haul", "streak", "best_streak",
)


def empty_profile(player_id: str) -> dict:
    return {
        "_id": player_id,
        "guita": 0,
        "respeto": 0,
        "stash": {},
        "loadout": [],
        "wardrobe": [],
        "outfit": empty_outfit(),
        "weapon": None,
        "stats": {k: 0 for k in STAT_KEYS},
    }


def rank_for(respeto: int) -> dict:
    """El rango actual, y cuanto falta para el siguiente (None si ya es el ultimo)."""
    current = RANKS[0]
    nxt = None
    for i, (threshold, name) in enumerate(RANKS):
        if respeto >= threshold:
            current = (threshold, name)
            nxt = RANKS[i + 1] if i + 1 < len(RANKS) else None
    return {
        "name": current[1],
        "respeto": respeto,
        "next_name": nxt[1] if nxt else None,
        "next_at": nxt[0] if nxt else None,
    }


def respeto_for(extracted: bool, cash: int, won: bool) -> int:
    """Respeto que deja una incursion. Caer no resta: ya se perdio el botin."""
    gained = 0
    if extracted:
        gained += 20 + max(0, cash) // 50
    if won:
        gained += 30
    return gained


def validate_loadout(items: list[str], stash: dict[str, int]) -> str | None:
    """None si el equipo elegido es valido; si no, el motivo."""
    if len(items) > MAX_LOADOUT:
        return f"Se pueden llevar hasta {MAX_LOADOUT} objetos."
    if len(set(items)) != len(items):
        return "No se puede llevar dos veces el mismo objeto."
    for item in items:
        if item not in CATALOG:
            return f"No existe el objeto {item}."
        if stash.get(item, 0) < 1:
            return f"No tenés {CATALOG[item].name} en el bolso."
    return None


def take_loadout(profile: dict) -> list[str]:
    """Saca del bolso el equipo elegido que todavia este, y lo devuelve: entra en juego.

    Lo que ya no esta (se elegio y despues se perdio) se descarta en silencio y el elegido
    queda solo con lo que sigue habiendo, asi la proxima vez no vuelve a fallar.
    """
    stash = profile.setdefault("stash", {})
    taken = []
    for item in profile.get("loadout", []):
        if item in CATALOG and stash.get(item, 0) > 0:
            stash[item] -= 1
            if stash[item] == 0:
                del stash[item]
            taken.append(item)
    return taken


def settle_raid(profile: dict, items: list[str], extracted: bool, cash: int, kills: int, won: bool,
                weapon: str | None = None) -> dict:
    """Aplica el resultado de una incursion al perfil (lo modifica) y devuelve el resumen.

    El arma con la que se entro sigue la misma regla que el equipo: vuelve al bolso si se extrajo
    y se pierde si se cayo. La ropa no se toca: es para siempre.
    """
    stats = profile.setdefault("stats", {k: 0 for k in STAT_KEYS})
    for k in STAT_KEYS:
        stats.setdefault(k, 0)
    stash = profile.setdefault("stash", {})
    cash = max(0, cash)

    stats["raids"] += 1
    stats["kills"] += max(0, kills)
    banked = 0
    kept_items: list[str] = []

    if extracted:
        banked = cash
        kept_items = list(items)
        for item in items:
            stash[item] = stash.get(item, 0) + 1
        if weapon in WEAPONS:
            stash[weapon] = stash.get(weapon, 0) + 1
        stats["extractions"] += 1
        stats["cash_extracted"] += cash
        stats["best_haul"] = max(stats["best_haul"], cash)
        stats["streak"] += 1
        stats["best_streak"] = max(stats["best_streak"], stats["streak"])
    else:
        stats["deaths"] += 1
        stats["streak"] = 0
        # El seguro se gasta: salva la mitad de la guita y se va con el resto del equipo.
        if "seguro" in items:
            banked = cash // 2

    if won:
        stats["wins"] += 1

    # El equipo elegido queda solo con lo que sigue habiendo en el bolso: lo perdido no se
    # vuelve a "llevar" en la proxima, y el cliente puede leer el elegido como lo que entro.
    profile["loadout"] = [i for i in profile.get("loadout", []) if stash.get(i, 0) > 0]
    if profile.get("weapon") and stash.get(profile["weapon"], 0) < 1:
        profile["weapon"] = None

    gained = respeto_for(extracted, cash, won)
    profile["guita"] = profile.get("guita", 0) + banked
    profile["respeto"] = profile.get("respeto", 0) + gained
    return {"banked": banked, "respeto": gained, "kept_items": kept_items,
            "lost_items": [] if extracted else list(items),
            "lost_weapon": None if extracted else weapon}


# ── Incursiones por relay (P2P) ───────────────────────────────────────────────────────────
# Sin servidor dedicado nadie neutral arbitra la partida: cada jugador reporta solo la suya, con
# su propia sesion, y el master le cree con topes. Asi un host no puede tocar el bolso de otro, y
# el que hace trampa con su propio cliente gana poco y despacio.

# Lo maximo que paga una incursion por relay. Una muy buena saca ~3000.
P2P_MAX_CASH = 4000
# Bajas maximas que se anotan de una incursion por relay.
P2P_MAX_KILLS = 30
# Una incursion por relay que termina antes de esto no paga (no da el tiempo para salir de verdad).
P2P_MIN_RAID_SECONDS = 20
# Entre el arranque de una incursion por relay y la siguiente.
P2P_START_COOLDOWN_SECONDS = 60


def p2p_start_wait(last_start: float | None, now: float) -> float:
    """Segundos que faltan para poder arrancar otra incursion por relay (0 si ya se puede)."""
    if last_start is None:
        return 0.0
    return max(0.0, P2P_START_COOLDOWN_SECONDS - (now - last_start))


def clamp_p2p_result(extracted: bool, cash: int, kills: int, won: bool,
                     started: float, now: float) -> tuple[bool, int, int, bool]:
    """El resultado que reporto un jugador, con los topes de una partida sin arbitro.

    Si termino demasiado rapido no cuenta como salida: el equipo se pierde igual que al caer.
    """
    if now - started < P2P_MIN_RAID_SECONDS:
        return False, 0, 0, False
    return (extracted,
            max(0, min(cash, P2P_MAX_CASH)),
            max(0, min(kills, P2P_MAX_KILLS)),
            won and extracted)
