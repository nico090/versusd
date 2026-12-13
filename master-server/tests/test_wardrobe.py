"""Ropa (para siempre, se ve en todos los modos) y armas de fuego (solo extraccion, se pierden al caer)."""

from app import progression as prog

from .conftest import SERVER_HEADERS
from .test_profile import _give_guita, _player


# ── Reglas puras ───────────────────────────────────────────────────────────────


def test_every_garment_has_a_real_slot():
    for garment in prog.WARDROBE.values():
        assert garment.slot in prog.SLOTS, garment.id
    # Al menos una prenda por ranura, para que la pestaña no tenga huecos.
    assert {g.slot for g in prog.WARDROBE.values()} == set(prog.SLOTS)


def test_ids_do_not_collide_between_catalogs():
    # El bolso guarda equipo y armas en el mismo diccionario.
    assert not set(prog.CATALOG) & set(prog.WEAPONS)
    assert not set(prog.CATALOG) & set(prog.WARDROBE)
    assert not set(prog.WEAPONS) & set(prog.WARDROBE)


def test_garments_cost_more_than_weapons():
    # La ropa es para siempre y es una meta; las armas se pierden.
    assert min(g.price for g in prog.WARDROBE.values()) > max(w.price for w in prog.WEAPONS.values())


def test_outfit_validation():
    assert prog.validate_outfit_change("cabeza", "gorro_lana", ["gorro_lana"]) is None
    assert prog.validate_outfit_change("cabeza", None, []) is None
    assert prog.validate_outfit_change("torso", "gorro_lana", ["gorro_lana"]) is not None
    assert prog.validate_outfit_change("cabeza", "gorro_lana", []) is not None
    assert prog.validate_outfit_change("sombrero", None, []) is not None
    assert prog.validate_outfit_change("cabeza", "nada", ["nada"]) is not None


def test_weapon_is_lost_when_dying_and_returns_when_extracting():
    profile = prog.empty_profile("p")
    profile["stash"] = {"revolver": 1}
    profile["weapon"] = "revolver"
    taken = prog.take_weapon(profile)
    assert taken == "revolver" and profile["stash"] == {}
    summary = prog.settle_raid(profile, [], extracted=False, cash=0, kills=0, won=False, weapon=taken)
    assert summary["lost_weapon"] == "revolver"
    assert profile["stash"] == {} and profile["weapon"] is None

    profile = prog.empty_profile("p")
    profile["stash"] = {"escopeta": 1}
    profile["weapon"] = "escopeta"
    taken = prog.take_weapon(profile)
    prog.settle_raid(profile, [], extracted=True, cash=0, kills=0, won=False, weapon=taken)
    assert profile["stash"] == {"escopeta": 1} and profile["weapon"] == "escopeta"


def test_wardrobe_survives_a_death():
    profile = prog.empty_profile("p")
    profile["wardrobe"] = ["botines"]
    profile["outfit"]["calzado"] = "botines"
    prog.settle_raid(profile, [], extracted=False, cash=500, kills=0, won=False)
    assert profile["wardrobe"] == ["botines"] and profile["outfit"]["calzado"] == "botines"


# ── API ────────────────────────────────────────────────────────────────────────


def test_buy_and_wear_a_garment(client):
    pid, headers = _player(client, "ropero")
    assert client.post("/profile/me/wardrobe/buy", json={"item": "ojotas"}, headers=headers).status_code == 409
    _give_guita(client, pid, 1500)
    r = client.post("/profile/me/wardrobe/buy", json={"item": "ojotas"}, headers=headers)
    assert r.status_code == 200
    assert r.json()["wardrobe"] == ["ojotas"] and r.json()["guita"] == 300
    # Es para siempre: no se compra dos veces.
    assert client.post("/profile/me/wardrobe/buy", json={"item": "ojotas"}, headers=headers).status_code == 409

    r = client.put("/profile/me/outfit", json={"slot": "calzado", "item": "ojotas"}, headers=headers)
    assert r.status_code == 200
    assert {"slot": "calzado", "item": "ojotas"} in r.json()["outfit"]
    # En la ranura equivocada, o algo que no tiene, no.
    assert client.put("/profile/me/outfit", json={"slot": "torso", "item": "ojotas"}, headers=headers).status_code == 400
    assert client.put("/profile/me/outfit", json={"slot": "cabeza", "item": "gorro_lana"}, headers=headers).status_code == 400
    # Sacarsela.
    r = client.put("/profile/me/outfit", json={"slot": "calzado", "item": ""}, headers=headers)
    assert {"slot": "calzado", "item": ""} in r.json()["outfit"]


def test_unknown_garment_is_404(client):
    _pid, headers = _player(client, "nadie")
    assert client.post("/profile/me/wardrobe/buy", json={"item": "smoking"}, headers=headers).status_code == 404


def test_server_reads_outfits_but_players_cannot(client):
    pid, headers = _player(client, "modelo")
    _give_guita(client, pid, 2000)
    client.post("/profile/me/wardrobe/buy", json={"item": "botines"}, headers=headers)
    client.put("/profile/me/outfit", json={"slot": "calzado", "item": "botines"}, headers=headers)

    body = {"player_ids": [pid, "desconocido"]}
    assert client.post("/profile/outfits", json=body, headers=headers).status_code == 401
    r = client.post("/profile/outfits", json=body, headers=SERVER_HEADERS).json()
    assert r["outfits"] == [{"player_id": pid, "items": ["", "", "", "botines"]}]


def test_weapon_goes_in_with_the_raid_and_is_lost_on_death(client):
    pid, headers = _player(client, "tirador")
    _give_guita(client, pid, 1000)
    assert client.post("/profile/me/buy", json={"item": "revolver"}, headers=headers).status_code == 200
    assert client.put("/profile/me/weapon", json={"weapon": "escopeta"}, headers=headers).status_code == 400
    assert client.put("/profile/me/weapon", json={"weapon": "revolver"}, headers=headers).status_code == 200

    start = client.post("/profile/raid-start", json={"raid_id": "w1", "player_ids": [pid]}, headers=SERVER_HEADERS)
    loadout = start.json()["loadouts"][0]
    assert loadout["weapon"] == "revolver" and loadout["outfit"] == ["", "", "", ""]
    # Reintento del servidor: lo mismo, sin sacar dos veces.
    again = client.post("/profile/raid-start", json={"raid_id": "w1", "player_ids": [pid]}, headers=SERVER_HEADERS)
    assert again.json()["loadouts"][0]["weapon"] == "revolver"

    client.post("/profile/raid-result", json={"raid_id": "w1", "results": [
        {"player_id": pid, "extracted": False}]}, headers=SERVER_HEADERS)
    me = client.get("/profile/me", headers=headers).json()
    assert me["weapon"] == "" and me["stash"] == []


def test_guests_cannot_buy_clothes(client):
    guest = client.post("/auth/guest", json={}).json()
    headers = {"Authorization": f"Bearer {guest['access_token']}"}
    assert client.post("/profile/me/wardrobe/buy", json={"item": "ojotas"}, headers=headers).status_code == 403
