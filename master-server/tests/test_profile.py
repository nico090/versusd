from app import progression as prog

from .conftest import SERVER_HEADERS, auth_header


def _player(client, name):
    headers = auth_header(client, name, "pw")
    pid = client.post("/auth/login", json={"username": name, "password": "pw"}).json()["player_id"]
    return pid, headers


def _give_guita(client, pid, amount, raid="seed"):
    """La unica forma de ganar guita es sacarla de una incursion."""
    client.post("/profile/raid-start", json={"raid_id": raid, "player_ids": [pid]}, headers=SERVER_HEADERS)
    client.post("/profile/raid-result", json={"raid_id": raid, "results": [
        {"player_id": pid, "extracted": True, "cash": amount}]}, headers=SERVER_HEADERS)


# ── Reglas puras ───────────────────────────────────────────────────────────────


def test_rank_thresholds():
    assert prog.rank_for(0)["name"] == "Pibe"
    assert prog.rank_for(99)["next_name"] == "Hincha"
    assert prog.rank_for(100)["name"] == "Hincha"
    top = prog.rank_for(5000)
    assert top["name"] == "Capo" and top["next_name"] is None


def test_dying_loses_carried_cash_and_gear():
    profile = prog.empty_profile("p")
    summary = prog.settle_raid(profile, ["manopla"], extracted=False, cash=900, kills=2, won=False)
    assert profile["guita"] == 0
    assert profile["stash"] == {}
    assert summary["lost_items"] == ["manopla"]
    assert profile["stats"]["deaths"] == 1 and profile["stats"]["kills"] == 2


def test_extracting_banks_cash_and_returns_gear():
    profile = prog.empty_profile("p")
    prog.settle_raid(profile, ["zapatillas"], extracted=True, cash=500, kills=0, won=True)
    assert profile["guita"] == 500
    assert profile["stash"] == {"zapatillas": 1}
    assert profile["stats"]["best_haul"] == 500 and profile["stats"]["wins"] == 1
    assert profile["respeto"] == 20 + 500 // 50 + 30


def test_insurance_saves_half_when_dying():
    profile = prog.empty_profile("p")
    prog.settle_raid(profile, ["seguro", "botiquin"], extracted=False, cash=801, kills=0, won=False)
    assert profile["guita"] == 400
    assert profile["stash"] == {}


def test_streak_resets_on_death():
    profile = prog.empty_profile("p")
    for _ in range(3):
        prog.settle_raid(profile, [], True, 10, 0, False)
    prog.settle_raid(profile, [], False, 10, 0, False)
    assert profile["stats"]["streak"] == 0 and profile["stats"]["best_streak"] == 3


def test_loadout_validation():
    stash = {"manopla": 1, "seguro": 2}
    assert prog.validate_loadout(["manopla", "seguro"], stash) is None
    assert prog.validate_loadout(["manopla", "manopla"], stash)
    assert prog.validate_loadout(["botiquin"], stash)
    assert prog.validate_loadout(["manopla", "seguro", "botiquin"], {"manopla": 1, "seguro": 1, "botiquin": 1})


# ── API ────────────────────────────────────────────────────────────────────────


def test_new_profile_is_empty(client):
    _, headers = _player(client, "nuevo")
    r = client.get("/profile/me", headers=headers).json()
    assert r["guita"] == 0 and r["rank"]["name"] == "Pibe" and r["stash"] == []
    assert {i["id"] for i in r["catalog"]} == set(prog.CATALOG)


def test_buy_needs_enough_guita(client):
    pid, headers = _player(client, "comprador")
    assert client.post("/profile/me/buy", json={"item": "manopla"}, headers=headers).status_code == 409
    _give_guita(client, pid, 500)
    r = client.post("/profile/me/buy", json={"item": "manopla"}, headers=headers)
    assert r.status_code == 200
    assert r.json()["guita"] == 100 and r.json()["stash"] == [{"id": "manopla", "count": 1}]


def test_players_cannot_report_raids(client):
    pid, headers = _player(client, "tramposo")
    body = {"raid_id": "r", "results": [{"player_id": pid, "extracted": True, "cash": 99999}]}
    assert client.post("/profile/raid-result", json=body, headers=headers).status_code == 401
    assert client.get("/profile/me", headers=headers).json()["guita"] == 0


def test_full_raid_with_gear_at_risk(client):
    pid, headers = _player(client, "arriesgado")
    _give_guita(client, pid, 1000)
    client.post("/profile/me/buy", json={"item": "manopla"}, headers=headers)
    assert client.put("/profile/me/loadout", json={"items": ["manopla"]}, headers=headers).status_code == 200

    start = client.post("/profile/raid-start", json={"raid_id": "r1", "player_ids": [pid]}, headers=SERVER_HEADERS)
    assert start.json()["loadouts"] == [{"player_id": pid, "items": ["manopla"], "weapon": "", "outfit": ["", "", "", ""]}]
    # Mientras dura la incursion el equipo no esta en el bolso.
    assert client.get("/profile/me", headers=headers).json()["stash"] == []

    client.post("/profile/raid-result", json={"raid_id": "r1", "results": [
        {"player_id": pid, "extracted": False, "cash": 700}]}, headers=SERVER_HEADERS)
    me = client.get("/profile/me", headers=headers).json()
    assert me["guita"] == 600 and me["stash"] == [] and me["stats"]["deaths"] == 1
    # Lo perdido sale del equipo elegido.
    assert me["loadout"] == []


def test_raid_result_counts_once(client):
    pid, headers = _player(client, "doble")
    client.post("/profile/raid-start", json={"raid_id": "r2", "player_ids": [pid]}, headers=SERVER_HEADERS)
    body = {"raid_id": "r2", "results": [{"player_id": pid, "extracted": True, "cash": 300}]}
    client.post("/profile/raid-result", json=body, headers=SERVER_HEADERS)
    client.post("/profile/raid-result", json=body, headers=SERVER_HEADERS)
    assert client.get("/profile/me", headers=headers).json()["guita"] == 300


def test_guests_do_not_progress(client):
    guest = client.post("/auth/guest", json={}).json()
    headers = {"Authorization": f"Bearer {guest['access_token']}"}
    start = client.post("/profile/raid-start", json={"raid_id": "g", "player_ids": [guest["player_id"]]},
                        headers=SERVER_HEADERS)
    assert start.json()["loadouts"] == []
    assert client.post("/profile/me/buy", json={"item": "seguro"}, headers=headers).status_code == 403


def test_leaderboard_orders_by_respeto(client):
    a, headers = _player(client, "aaa")
    b, _ = _player(client, "bbb")
    _give_guita(client, a, 100, raid="ra")
    _give_guita(client, b, 2000, raid="rb")
    entries = client.get("/profile/leaderboard", headers=headers).json()["entries"]
    assert [e["username"] for e in entries[:2]] == ["bbb", "aaa"]
