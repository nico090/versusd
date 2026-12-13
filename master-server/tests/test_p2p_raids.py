"""Incursiones por relay: cada jugador reporta la suya, con topes porque no hay arbitro."""

from app import progression as prog
from app.routers import profile as profile_router

from .test_profile import _give_guita, _player


class _Clock:
    def __init__(self, now: float = 1_000_000.0):
        self.now = now

    def __call__(self) -> float:
        return self.now


def _clock(monkeypatch) -> _Clock:
    clock = _Clock()
    monkeypatch.setattr(profile_router.time, "time", clock)
    return clock


# ── Reglas puras ───────────────────────────────────────────────────────────────


def test_p2p_result_is_capped():
    assert prog.clamp_p2p_result(True, 999_999, 500, True, 0, 300) == (True, prog.P2P_MAX_CASH, prog.P2P_MAX_KILLS, True)
    assert prog.clamp_p2p_result(True, -5, -1, False, 0, 300) == (True, 0, 0, False)
    # Ganar sin salir no existe.
    assert prog.clamp_p2p_result(False, 100, 1, True, 0, 300) == (False, 100, 1, False)


def test_too_short_p2p_raid_counts_as_a_loss():
    assert prog.clamp_p2p_result(True, 3000, 2, True, 0, prog.P2P_MIN_RAID_SECONDS - 1) == (False, 0, 0, False)


def test_p2p_start_cooldown():
    assert prog.p2p_start_wait(None, 100) == 0
    assert prog.p2p_start_wait(100, 100) == prog.P2P_START_COOLDOWN_SECONDS
    assert prog.p2p_start_wait(100, 100 + prog.P2P_START_COOLDOWN_SECONDS) == 0


# ── API ────────────────────────────────────────────────────────────────────────


def test_relay_raid_pays_and_keeps_gear(client, monkeypatch):
    clock = _clock(monkeypatch)
    pid, headers = _player(client, "relayero")
    _give_guita(client, pid, 1000)
    client.post("/profile/me/buy", json={"item": "manopla"}, headers=headers)
    client.post("/profile/me/buy", json={"item": "revolver"}, headers=headers)
    client.put("/profile/me/loadout", json={"items": ["manopla"]}, headers=headers)
    client.put("/profile/me/weapon", json={"weapon": "revolver"}, headers=headers)

    start = client.post("/profile/me/raid-start", json={"raid_id": "a"}, headers=headers)
    assert start.status_code == 200
    assert start.json()["items"] == ["manopla"] and start.json()["weapon"] == "revolver"
    # Reintento: lo mismo, sin sacar dos veces.
    again = client.post("/profile/me/raid-start", json={"raid_id": "a"}, headers=headers)
    assert again.json()["items"] == ["manopla"]
    assert client.get("/profile/me", headers=headers).json()["stash"] == []

    clock.now += 200
    r = client.post("/profile/me/raid-result", json={"raid_id": "a", "extracted": True, "cash": 900, "kills": 2},
                    headers=headers)
    assert r.status_code == 200
    me = r.json()
    assert me["guita"] == 1000 - 400 - 450 + 900
    assert {"id": "manopla", "count": 1} in me["stash"] and {"id": "revolver", "count": 1} in me["stash"]
    # No se cobra dos veces.
    assert client.post("/profile/me/raid-result", json={"raid_id": "a", "extracted": True, "cash": 900},
                       headers=headers).status_code == 409


def test_relay_raid_cash_is_capped(client, monkeypatch):
    clock = _clock(monkeypatch)
    pid, headers = _player(client, "tramposo")
    client.post("/profile/me/raid-start", json={"raid_id": "t"}, headers=headers)
    clock.now += 300
    me = client.post("/profile/me/raid-result", json={"raid_id": "t", "extracted": True, "cash": 10_000_000},
                     headers=headers).json()
    assert me["guita"] == prog.P2P_MAX_CASH


def test_relay_raid_cooldown_and_abandoned_raid_is_lost(client, monkeypatch):
    clock = _clock(monkeypatch)
    pid, headers = _player(client, "apurado")
    _give_guita(client, pid, 500)
    client.post("/profile/me/buy", json={"item": "botiquin"}, headers=headers)
    client.put("/profile/me/loadout", json={"items": ["botiquin"]}, headers=headers)
    client.post("/profile/me/raid-start", json={"raid_id": "1"}, headers=headers)

    assert client.post("/profile/me/raid-start", json={"raid_id": "2"}, headers=headers).status_code == 429

    # Se fue sin reportar la primera: al arrancar otra, aquella cuenta como caida.
    clock.now += prog.P2P_START_COOLDOWN_SECONDS
    assert client.post("/profile/me/raid-start", json={"raid_id": "2"}, headers=headers).status_code == 200
    me = client.get("/profile/me", headers=headers).json()
    assert me["stash"] == [] and me["stats"]["deaths"] == 1


def test_cannot_close_someone_elses_relay_raid(client, monkeypatch):
    clock = _clock(monkeypatch)
    _pid, headers = _player(client, "dueno")
    _pid2, headers2 = _player(client, "vivo")
    client.post("/profile/me/raid-start", json={"raid_id": "x"}, headers=headers)
    clock.now += 100
    assert client.post("/profile/me/raid-result", json={"raid_id": "x", "extracted": True, "cash": 100},
                       headers=headers2).status_code == 409


def test_guests_do_not_start_relay_raids(client):
    guest = client.post("/auth/guest", json={}).json()
    headers = {"Authorization": f"Bearer {guest['access_token']}"}
    assert client.post("/profile/me/raid-start", json={"raid_id": "g"}, headers=headers).status_code == 403
