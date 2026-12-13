# VersusD — Arquitectura

Cómo está armado el juego hoy: las piezas, quién manda sobre qué dato, cómo viaja una partida
de punta a punta y dónde vive cada sistema. Para desplegar, [`docs/DEPLOY.md`](docs/DEPLOY.md).
Para las trampas del port y cómo se verifica un cambio, [`CLAUDE.md`](CLAUDE.md).

> Al 2026-12-13. Si un dato de acá contradice al código, manda el código: corregí este archivo
> en el mismo commit.

---

## 1. Las piezas

| Pieza | Tecnología | Qué hace |
|-------|-----------|----------|
| **Cliente** | Unity 6000.0.52f1, URP, Mirror | Windows, Android y WebGL. Dibuja, lee el input y, en una sala por relay, también hace de servidor (host). |
| **Servidor dedicado (DS)** | El mismo build, headless en Linux, en Docker | Una partida por contenedor. **Hoy apagado por costo** (`MasterServerFacade.RelayOnly = true`). |
| **Relay** | Light Reflective Mirror (`relay-server/`) | Reenvía el tráfico entre el host y los clientes sin abrir puertos. |
| **Master server** | FastAPI + MongoDB (`master-server/`) | Cuentas, salas, levantar DS a pedido, y la progresión (guita, respeto, bolso, ropa). |

```mermaid
graph LR
    subgraph VPS
        MS[Master server<br/>FastAPI :8001]
        DB[(MongoDB)]
        RL[Relay LRM]
        DS[DS a pedido<br/>apagado hoy]
        MS --- DB
        MS -. docker run .-> DS
    end
    H[Cliente host<br/>servidor + cliente]
    C1[Cliente]
    C2[Cliente WebGL]
    H -- REST --> MS
    C1 -- REST --> MS
    H <-- Mirror por relay --> RL
    C1 <-- Mirror por relay --> RL
    C2 -. WebSocket, solo a DS .-> DS
```

**Consecuencia de `RelayOnly`:** el navegador (WebGL) solo sabe entrar a salas dedicadas, así
que con el DS apagado no tiene dónde jugar. Volver a `false` reabre los dos caminos.

---

## 2. Quién manda sobre cada dato

La regla del proyecto: **un dato tiene un solo dueño**, y el resto lo lee.

| Dato | Dueño | Cómo llega a los demás |
|------|-------|------------------------|
| Reloj, fase, modo, marcador, pelota, equipos | `NetworkGameState` en el servidor | SyncVars (18). Sin hooks para lógica de servidor (ver CLAUDE.md). |
| Vida, acciones, equipo, ropa, arma de un personaje | `ServerCharacter` en el servidor | SyncVars (16) + `ServerActionPlayer` → RPC a `ClientActionPlayer`. |
| Elección de puesto y colores en la sala | `NetworkCharSelection` | `SyncList` / `SyncDictionary` por PlayerId. |
| Reglas y balance | Código: `DeathmatchRules`, `FootballRules`, `ExtractionRules`, `HeroBalance`, `NpcBalance`, `WeaponRules`, `WardrobeRules` | Compilado igual en cliente y servidor. **No** en `.asset`. |
| Nombres que ve el jugador | `FootballNames` (puestos, poderes, enemigos) y `Relato` (feed, gritos, zócalo, salas) | Código, solo cliente. |
| Guita, respeto, bolso, ropa, rango | Master (`profiles`, `raids` en Mongo) | REST. El DS reporta con `X-Server-Secret`; por relay cada cliente reporta lo suyo con topes (`progression.P2P_*`). |
| Identidad del jugador | Master (`PlayerId`) | Nunca usar el `connectionId` de Mirror para reconocerse (ver CLAUDE.md). Por relay, el `PlayerId` de la partida es el GUID local de `ClientAuthPayload`. |

---

## 3. Una partida de punta a punta

Escenas: `Startup → MainMenu → CharSelect → BossRoom → PostGame`.

```mermaid
sequenceDiagram
    participant J as Jugador (host)
    participant MS as Master
    participant RL as Relay
    participant O as Otro jugador

    J->>MS: POST /auth/login (o /auth/guest)
    J->>RL: registra la sala, recibe relay_server_id
    J->>MS: POST /lobby/relay {name, relay_server_id}
    J->>J: StartHost por relay → CharSelect
    O->>MS: GET /lobby  (o código de sala)
    O->>MS: POST /lobby/{id}/join
    MS-->>O: datos del relay + join token
    O->>RL: Mirror connect
    Note over J,O: CharSelect: puesto, colores, modo (lo elige el líder)
    J->>J: LoadScene BossRoom → ArenaBuilder arma el mapa del modo
    Note over J,O: Partida: calentamiento → normal → tramo final → fin
    J->>J: LoadScene PostGame
    O->>MS: POST /profile/me/raid-result (solo extracción, por relay)
```

Con DS el flujo es el mismo, salvo que la sala la pide `POST /lobby/dedicated`, el master
levanta un contenedor y es el DS quien reporta los resultados (`/profile/raid-*`).

### Dentro de la arena

`ServerBossRoomState` es el director de la escena de juego en el servidor:

1. `ArenaBuilder.Build(escena, modo)` apaga la arena del sample y arma la del modo a partir de
   `ArenaLayout` (plano puro, semilla fija, testeado): **Potrero** (todos contra todos),
   **Estadio** (fútbol) o **Puerto** (extracción). Corre igual en servidor y cliente, re-hornea
   el NavMesh y deja los bordes en `TryGetPlayBounds`.
2. Según el modo, levanta un director propio:
   - **Todos contra todos:** `ServerScoreTracker` + `DeathmatchScoring`. Las bajas valen doble en
     el tramo final; El Referí entra a la cancha antes del final (`ServerBossSpawner`).
   - **Fútbol:** `ServerFootballDirector` simula la pelota (estado en `NetworkGameState`, sin
     prefab de red) con `FootballLogic`; los equipos los arma `FootballTeams`.
   - **Extracción:** `ServerExtractionDirector` con `ExtractionLogic`: botín, salidas, "cae la
     cana", policías (`ServerZoneSpawner`, `AIBrain`), 2 a 4 equipos.
3. Los bots (`VersusD.Bots`) son conexiones Mirror falsas que juegan con el mismo input que una
   persona. `BotDirector` es la costura del lado de Gameplay; `BotBrain` decide.

---

## 4. Los assemblies y sus flechas

Simplificado (faltan `Utils`, `Audio`, `Navigation`, `CameraUtils`, `VisualEffects`, que son
hojas sin dependencias propias):

```mermaid
graph BT
    MSC[MasterServer]
    INF[Infrastructure]
    CM[ConnectionManagement]
    DSV[DedicatedServer]
    MIR[Mirror]
    GP[Gameplay]
    UI[UI]
    BOTS[Bots]
    AL[ApplicationLifecycle]
    ED[Editor]
    T[Tests.Runtime]
    CM --> MSC
    CM --> INF
    DSV --> CM
    MIR --> CM
    GP --> DSV
    GP --> MIR
    UI --> GP
    BOTS --> GP
    AL --> GP
    ED --> UI
    T --> BOTS
```

Las flechas van en una sola dirección. `Gameplay` nunca conoce a `UI` ni a `Bots`: cuando los
necesita, pasa por una costura declarada de su lado (`IClientInputSource`,
`NetworkGameState.ClientStarted`, `BotDirector`). Por qué `Gameplay` no se parte más está en
CLAUDE.md.

---

## 5. La capa visual vive en runtime

Casi todo lo que se ve **no está en prefabs ni escenas**: se arma en C# al cargar cada escena.
Es una decisión, no un accidente: con el Editor abierto, editar un asset en disco no llega al
build (ver CLAUDE.md), y así el aspecto tiene una sola fuente.

`UI/GameBootstrap.cs` es el **único arranque del cliente**: instala cada sistema en un orden
escrito, y nada si la build no dibuja (servidor headless). Los grupos:

| Grupo | Sistemas | Qué hacen |
|-------|----------|-----------|
| Calidad | `GraphicsQuality` | Nivel gráfico antes de la primera escena. |
| Piel de la UI | `ToonMenuRestyler`, `UIStyleSweep`, `UIKit`, `ToonMenuSkin`, `HudSkin`, `UI/Style/*` | Repintan los prefabs del sample y arman los paneles nuevos con la paleta de `UIColors`, letras de `UIFonts`, iconos `UIGlyphs`. |
| Pantallas | `InicioScreen`, `ModeSelectorUI`, `ClubSelectorUI`, `BolsoUI`, `VestuarioScreen`, `PauseMenuUI` | Menú, sala, bolso y vestuario. |
| HUD | `DeathmatchHUD`, `RaidHUD`, `ZoneIndicatorHUD`, `MovementHUD`, `ArenaMapUI`, `PartyHUD` | Marcador de TV, feed con `Relato`, extracción, mapa (Tab). |
| Escenario | `ClientArenaVisuals`, `ClientArenaRestyle`, `ClientArenaTextures`, `ClientStadiumVisuals`, `ClientSceneLighting`, `ClientZoneVisuals`, `ClientLootVisuals` | Modelos de primitivas, texturas procedurales, tribuna, luz. |
| Personajes | `ClientBarraTint`, `ClientCharacterLook`, `ClientKitTexture`, `ClientToonPaint`, `ClientToonOutline`, `ClientFootballProps`, `ClientWeaponModels`, `ClientHeadwear`, `ClientPoliceHead` | Camiseta por huesos, silueta y pelo por puesto, acabado toon, armas. |
| Cámara e input | `ShoulderCamera`, `CameraOrbitYaw`, `MouseCameraOrbit`, `TouchCameraOrbit`, `MobileMovementJoystick`, `MobileZoomBar` | Cámara al hombro y controles táctiles. |
| Progreso | `ClientRaidReporter` | Por relay, reporta la incursión propia al master. |

La línea de arte (paleta, letras, reglas) está en [`docs/ARTE.md`](docs/ARTE.md); los pases de
Editor que todavía tocan assets, en [`docs/EDITOR-PASSES.md`](docs/EDITOR-PASSES.md).

---

## 6. Identidad argentina: dónde vive

Lo argentino está en varias capas, y cada una tiene un solo archivo dueño:

| Capa | Archivo | Qué decide |
|------|---------|-----------|
| Cómo se ve | `docs/ARTE.md`, `UIColors`, `ClubColors` | Paleta de Caminito, fileteado, camisetas por pares de colores (sin clubes reales). |
| Cómo se llaman las cosas | `FootballNames` | El Caudillo, el Chucky, el Turro, el Gacho; Palazo, Piedrazo, Molotov, Gambeta; la cana y El Comisario. |
| Cómo se cuenta | `Relato` | El feed ("le bajó la persiana a"), los gritos de gol, dobletes y tripletes, el zócalo EN VIVO, los trapos y los nombres de sala ("Potrero de Boedo"). |
| Quién juega | `BotProfileLibrary` (`NamePool`) | Los bots con apodo de barrio: Rulo, Tano, Flaco, Pocho, Bocha... |
| Rangos | `master-server/app/progression.py` (`RANKS`) | Pibe → Hincha → Barra → Barra brava → Capo. |

Regla: voseo, lunfardo de cancha y lugares reales sí; clubes, escudos, barras o cánticos
reales no.

---

## 7. API del master

"Jugador" = token del login; "Servidor" = header `X-Server-Secret` (solo el DS).

| Ruta | Quién | Para qué |
|------|-------|----------|
| `POST /auth/register`, `/auth/login`, `/auth/guest` | — | Cuenta o invitado. Con límite de intentos. |
| `GET /lobby` | — | Salas públicas (solo dedicadas). |
| `POST /lobby` | Jugador | Sala P2P directa (legado). |
| `POST /lobby/relay` | Jugador | Sala por relay: la de todos los días. |
| `POST /lobby/dedicated` | Jugador | Pide un DS (si `RelayOnly` lo permite). |
| `POST /lobby/{id}/join` | Jugador | Datos para conectarse + join token. |
| `DELETE /lobby/{id}/leave`, `POST /lobby/{id}/heartbeat` | Jugador / host | Salir y mantenerla viva. |
| `POST /servers/register`, `PUT /servers/{id}/heartbeat`, `GET /servers/{id}/allocation`, `DELETE /servers/{id}`, `POST /servers/validate-join-token` | Servidor | Ciclo de vida del DS. |
| `GET /profile/me`, `POST /profile/me/buy`, `PUT /profile/me/loadout`, `POST /profile/me/wardrobe/buy`, `PUT /profile/me/outfit`, `PUT /profile/me/weapon` | Jugador | Bolso, kiosco y vestuario. |
| `POST /profile/me/raid-start`, `/profile/me/raid-result` | Jugador | Progreso por relay, con topes. |
| `POST /profile/raid-start`, `/profile/raid-result`, `/profile/outfits` | Servidor | Progreso con DS. |
| `GET /profile/leaderboard` | — | Tabla. |
| `POST /stats/match-result`, `GET /stats/{player_id}` | Jugador / — | Estadísticas de partida. |
| `GET /health` | — | Vivo o no. |

La documentación interactiva sale sola en `/docs` (FastAPI).

---

## 8. Tiempos

| Timer | Valor | Para qué |
|-------|-------|----------|
| Heartbeat de servidor y de sala | 15 s | Mantener vivos el DS y la sala. |
| TTL de sala | 40 s | Una sala sin heartbeat se borra. |
| TTL de servidor | 60 s | Un DS caído se limpia. |
| Poll de asignación del DS | 5 s | El DS pregunta si ya tiene partida. |
| Espera de registro del contenedor | 20 s | Lo que el master espera a que el DS se anote. |
| Join token | 60 s | Un solo uso. |
| Incursión por relay | 1 por minuto, mín. 20 s, tope $4000 y 30 bajas | Acota la trampa posible sin DS. |

---

## 9. Dónde seguir leyendo

| Tema | Archivo |
|------|---------|
| Desplegar el master, el relay, el DS y WebGL | [`docs/DEPLOY.md`](docs/DEPLOY.md) |
| Probar el juego a mano | [`docs/SMOKE.md`](docs/SMOKE.md) |
| Sumar un poder o un héroe | [`docs/AGREGAR-PODER.md`](docs/AGREGAR-PODER.md), [`docs/AGREGAR-HEROE.md`](docs/AGREGAR-HEROE.md) |
| Línea de arte | [`docs/ARTE.md`](docs/ARTE.md) |
| Pases de Editor | [`docs/EDITOR-PASSES.md`](docs/EDITOR-PASSES.md) |
| Plan de optimización y orden | [`docs/plans/PLAN-OPTIMIZACION-Y-ORDEN.md`](docs/plans/PLAN-OPTIMIZACION-Y-ORDEN.md) |
| Tienda de la extracción | [`docs/plans/TIENDA-EXTRACCION.md`](docs/plans/TIENDA-EXTRACCION.md) |
