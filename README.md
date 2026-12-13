# VersusD

Pelea de barras en el barrio: hasta cuatro jugadores y bots se cruzan en un potrero, una
cancha o el puerto de noche, con cuatro puestos (el Caudillo, el Chucky, el Turro y el Gacho)
y tres modos: **todos contra todos**, **fútbol** y **extracción** (juntar botín y salir antes de
que caiga la cana). Corre en PC, Android y navegador.

Nació como el sample **BossRoom** de Unity y hoy comparte poco con él: se portó de Netcode
for GameObjects a **Mirror**, se cambió el modo cooperativo por deathmatch, se le puso
matchmaking propio con relay y servidor dedicado, y una identidad argentina de punta a punta
(ver [`docs/ARTE.md`](docs/ARTE.md)).

---

## Las piezas

| | |
|---|---|
| **Juego** (`com.unity.multiplayer.samples.coop/`) | Proyecto Unity 6. Cliente y servidor dedicado salen del **mismo build**; el server corre headless en Docker. |
| **Master server** (`master-server/`) | FastAPI + MongoDB. Auth, lobbies, progresión (guita, respeto, bolso, ropa) y spawn on-demand de un contenedor de game server por partida. |
| **Relay** (`relay-server/`) | Light Reflective Mirror, para que un host pueda jugar sin abrir puertos. |

Hoy todas las salas van **por relay**: uno de los jugadores hostea y los demás entran por la
lista o por código. El **servidor dedicado** está apagado por costo
(`MasterServerFacade.RelayOnly`) y vuelve con cambiar esa constante.

---

## Correrlo

Para jugar en local hace falta el proyecto abierto en Unity y el master server levantado:

```bash
cd master-server
docker compose up -d          # API en :8001, Mongo en :27018
```

El cliente es el Editor de Unity: no hace falta buildearlo para probar. Para probar contra un
**servidor dedicado** sí hay que buildear el server Linux y armar la imagen; el runbook completo
está en [`docs/DEPLOY.md`](docs/DEPLOY.md), con el build de navegador (WebGL) incluido.

---

## Antes de commitear

```powershell
pwsh Tools/check-repo.ps1        # metas, asmdef, SyncVars condicionales, escenas del build
pwsh Tools/check-compile.ps1     # compila el C# con Roslyn, sin abrir Unity
pwsh Tools/run-tests.ps1         # corre los tests de reglas puras, sin abrir Unity
```

Y para cambios de verdad, el checklist de humo: [`docs/SMOKE.md`](docs/SMOKE.md). Cada punto
cubre una regresión que el proyecto ya tuvo, y la mayoría **solo se ve en servidor dedicado**,
no jugando como host.

---

## Documentación

| | |
|---|---|
| [`CLAUDE.md`](CLAUDE.md) | Mapa del repo, las trampas del port a Mirror, y las convenciones. Empezá por acá. |
| [`ARCHITECTURE.md`](ARCHITECTURE.md) | Las piezas, quién es dueño de cada dato, una partida de punta a punta, API del master. |
| [`docs/DECISIONES.md`](docs/DECISIONES.md) | Por qué el proyecto hace las cosas como las hace. |
| [`docs/DEPLOY.md`](docs/DEPLOY.md) | Guía paso a paso del despliegue, WebGL incluido. |
| [`docs/SMOKE.md`](docs/SMOKE.md) | Checklist de humo. |
| [`docs/ARTE.md`](docs/ARTE.md) | La línea de arte: paleta, letras, personajes, UI. |
| [`docs/plans/PLAN-OPTIMIZACION-Y-ORDEN.md`](docs/plans/PLAN-OPTIMIZACION-Y-ORDEN.md) | El plan en curso. |
| `docs/plans/archive/` | Planes ya ejecutados. Es historia: no son la fuente de verdad. |

---

## Licencia

Basado en [Unity Boss Room](https://github.com/Unity-Technologies/com.unity.multiplayer.samples.coop),
bajo su licencia — ver [`LICENSE.md`](com.unity.multiplayer.samples.coop/LICENSE.md) y
[`Third Party Notices.md`](com.unity.multiplayer.samples.coop/Third%20Party%20Notices.md).
