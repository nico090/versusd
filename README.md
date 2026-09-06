# VersusD

Arena PvP de deathmatch: hasta cuatro jugadores y bots pelean por puntos en un mapa
cerrado, con héroes de distintas clases y poderes. Corre en PC y Android.

Nació como el sample **BossRoom** de Unity y hoy comparte poco con él: se portó de Netcode
for GameObjects a **Mirror**, se cambió el modo cooperativo por deathmatch, y se le puso una
arquitectura de servidor dedicado con matchmaking propio.

---

## Las piezas

| | |
|---|---|
| **Juego** (`com.unity.multiplayer.samples.coop/`) | Proyecto Unity 6. Cliente y servidor dedicado salen del **mismo build**; el server corre headless en Docker. |
| **Master server** (`master-server/`) | FastAPI + MongoDB. Auth, lobbies, estadísticas, y spawn on-demand de un contenedor de game server por partida. |
| **Relay** (`relay-server/`) | Light Reflective Mirror, para que un host pueda jugar sin abrir puertos. |

Se puede jugar de dos formas: **P2P**, donde uno de los jugadores hostea y se entra por
código, o **servidor dedicado**, que aparece en la búsqueda pública de salas.

---

## Correrlo

Para jugar en local hace falta el proyecto abierto en Unity y el master server levantado:

```bash
cd master-server
docker compose up -d          # API en :8001, Mongo en :27018
```

El cliente es el Editor de Unity: no hace falta buildearlo para probar. Para probar contra un
**servidor dedicado** sí hay que buildear el server Linux y armar la imagen; el runbook completo
está en [`DEPLOY.txt`](DEPLOY.txt).

---

## Antes de commitear

```powershell
pwsh Tools/check-repo.ps1        # metas, asmdef, SyncVars condicionales, escenas del build
pwsh Tools/check-compile.ps1     # compila el C# con Roslyn, sin abrir Unity
```

Y para cambios de verdad, el checklist de humo: [`docs/SMOKE.md`](docs/SMOKE.md). Cada punto
cubre una regresión que el proyecto ya tuvo, y la mayoría **solo se ve en servidor dedicado**,
no jugando como host.

---

## Documentación

| | |
|---|---|
| [`CLAUDE.md`](CLAUDE.md) | Mapa del repo, las trampas del port a Mirror, y las convenciones. Empezá por acá. |
| [`ARCHITECTURE.md`](ARCHITECTURE.md) | Arquitectura de red, API del master server, deploy y tuning. |
| [`DEPLOY.txt`](DEPLOY.txt) | Runbook paso a paso del despliegue. |
| [`docs/SMOKE.md`](docs/SMOKE.md) | Checklist de humo. |
| `docs/plans/archive/` | Planes ya ejecutados. Es historia: no son la fuente de verdad. |

---

## Licencia

Basado en [Unity Boss Room](https://github.com/Unity-Technologies/com.unity.multiplayer.samples.coop),
bajo su licencia — ver [`LICENSE.md`](com.unity.multiplayer.samples.coop/LICENSE.md) y
[`Third Party Notices.md`](com.unity.multiplayer.samples.coop/Third%20Party%20Notices.md).
