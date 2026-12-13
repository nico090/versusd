"""WebGL support: every game server also publishes a WebSocket (TCP) port, and the
API can opt in to CORS for the page that serves the browser build."""

from app import spawn
from app.config import settings


def test_game_server_publishes_udp_and_websocket_ports(monkeypatch):
    monkeypatch.setattr(settings, "websocket_port_offset", 10000)
    monkeypatch.setattr(settings, "game_server_ws_cert_dir", "")

    command = spawn.build_run_command(9003)

    assert "9003:9003/udp" in command
    assert "19003:19003/tcp" in command
    # No certificate configured: no mount and no wss variable.
    assert "WS_SSL_CERT_JSON=/certs/cert.json" not in command
    assert command[-1] == settings.game_server_image


def test_certificate_dir_is_mounted_for_wss(monkeypatch):
    monkeypatch.setattr(settings, "game_server_ws_cert_dir", "/etc/versused/certs")

    command = spawn.build_run_command(9000)

    assert "/etc/versused/certs:/certs:ro" in command
    assert "WS_SSL_CERT_JSON=/certs/cert.json" in command
    # The image name is still the last argument, after every option.
    assert command[-1] == settings.game_server_image


def test_cors_origin_list_parsing(monkeypatch):
    monkeypatch.setattr(settings, "cors_origins", " https://a.example.com , ,https://b.example.com")
    assert settings.cors_origin_list() == ["https://a.example.com", "https://b.example.com"]

    monkeypatch.setattr(settings, "cors_origins", "")
    assert settings.cors_origin_list() == []
