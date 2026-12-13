# VersusD

Arena PvP de deathmatch con bots, portada del sample **BossRoom** de Unity desde
Netcode for GameObjects a **Mirror**, con arquitectura de servidor dedicado.

La arquitectura (piezas, dueño de cada dato, flujo de una partida, API del master) está en
[`ARCHITECTURE.md`](ARCHITECTURE.md); el deploy, en [`docs/DEPLOY.md`](docs/DEPLOY.md); el plan
de optimización y orden, en [`docs/plans/PLAN-OPTIMIZACION-Y-ORDEN.md`](docs/plans/PLAN-OPTIMIZACION-Y-ORDEN.md). Este archivo es el mapa del repo, las trampas
conocidas y cómo se verifica un cambio.

---

## Mapa

| Carpeta | Qué es |
|---------|--------|
| `com.unity.multiplayer.samples.coop/` | El proyecto Unity: cliente y servidor dedicado son **el mismo build**. El nombre es heredado del sample; no es un paquete. |
| `master-server/` | Backend FastAPI + MongoDB: auth, lobbies y spawn on-demand de contenedores de game server. |
| `relay-server/` | Light Reflective Mirror, para jugar sin abrir puertos. |
| `Tools/` | Chequeos que corren sin Unity, `partir-clase.py` y los generadores de iconos, retratos y texturas de UI. |
| `docs/` | Checklist de humo, guias para sumar contenido y planes. `docs/plans/archive/` es historia, no la fuente de verdad. |

Dentro de Unity, casi todo el código vive en `Assets/Scripts/`:

| Assembly | Contenido |
|----------|-----------|
| `VersusD.Gameplay` | Acciones, personajes, estado de juego, configuración y la capa visual en runtime. 166 archivos. |
| `VersusD.UI` | Toda la UI, el input del jugador y las pantallas de menú, CharSelect, bolso y vestuario. 98 archivos. |
| `VersusD.Bots` | Los bots, como conexiones Mirror falsas. 10 archivos. |
| `VersusD.ConnectionManagement` | Máquina de estados de conexión. |
| `VersusD.Mirror` | NetworkManager propio y adaptaciones del port. |
| `VersusD.MasterServer` | Cliente REST del master server. |
| `VersusD.Editor` | Pases de Editor que **mutan assets**. Leer la sección de abajo antes de tocarlos. |

Las flechas entre assembly van en una sola dirección: `VersusD.UI` y `VersusD.Bots`
conocen a `Gameplay`, nunca al revés. Cuando el gameplay necesita algo de ellos, pasa por
una costura declarada de su lado: `IClientInputSource` y el evento `NetworkGameState.ClientStarted`
para la UI, `BotDirector` para los bots. Un `using` en la dirección contraria es un ciclo y
Unity no lo compila.

`Gameplay` no se parte más sin rediseñar: acciones y personajes son mutuamente recursivos
—26 archivos de `Action/` usan `ServerCharacter`, 35 archivos de afuera usan `Action`— y
`Configuration` tampoco es una base, porque `CharacterClass` guarda prototipos de `Action`.

Escenas vivas: `Startup → MainMenu → CharSelect → BossRoom → PostGame`.
`BossRoom.unity` es la arena (nombre heredado). `Scenes/BossRoom/` **no es una carpeta de
escenas**: es la carpeta de bake que Unity genera para la arena. Lo que hay ahí —
`LightingData.asset`, `GoodBaking.lighting`, `NavMesh-DungeonNavMesh 2.asset` y los seis
lightmaps— lo usa `BossRoom.unity` en vivo, pese al nombre. No borrar por el nombre.

---

## Verificar un cambio

Unity pide **6000.0.52f1** y esa versión no suele estar instalada, así que no se puede
compilar por batchmode. En su lugar:

```powershell
pwsh Tools/check-compile.ps1     # compila todos los asmdef con Roslyn, sin abrir Unity
pwsh Tools/check-repo.ps1        # metas, asmdef, SyncVars condicionales, escenas del build
pwsh Tools/run-tests.ps1         # corre los tests, tambien sin abrir Unity
```

`check-compile` referencia los DLL de `Library/ScriptAssemblies`, así que compila contra la
versión de Mirror y TMP que el proyecto realmente usa. Necesita que Unity haya abierto el
proyecto al menos una vez; por eso corre en local y **no** en CI. `check-repo` sí corre en CI.

`run-tests` compila `VersusD.Tests.Runtime` y ejecuta sus `[Test]` con un runner propio
(`Tools/TestRunner`) que los invoca por reflexión sobre .NET. Cubre lo que es función pura —las
reglas de puntaje, el punto de respawn, los pisos de cooldown y la elección de objetivo de los
bots—, que es justo donde están los bugs que ya costaron un ciclo. Lo que necesita el Editor
(`[UnityTest]`, una escena, un servidor levantado) se saltea y se informa al final: eso sigue
siendo trabajo del Test Runner de Unity.

Ninguno de los tres reemplaza probar el juego: [`docs/SMOKE.md`](docs/SMOKE.md).

---

## Trampas del port a Mirror

Todas estas costaron un ciclo de debug. Casi todas **solo fallan en servidor dedicado**, no
en host P2P: si probás como host, no las vas a ver.

**El servidor dedicado no es un cliente.** Los hooks de `[SyncVar(hook=...)]` de Mirror corren
solo en clientes (y en el host, porque también es cliente). En un DS headless puro **nunca
corren**. Cualquier lógica de servidor colgada de un hook está muerta ahí. Patrón de arreglo:
disparar el evento desde el setter de la propiedad bajo `isServer && !isClient`.

**Nunca poner un SyncVar bajo `#if`.** El DS es build release y el cliente es el Editor: el
Weaver genera `OnSerialize` distintos y todo spawn falla con `size mismatch`. `check-repo.ps1`
lo detecta.

**Ni en un archivo `partial` secundario.** Varias clases de red están partidas en
`Clase.Algo.cs` (`ServerCharacter`, `NetworkGameState`). Con partial, el orden de los campos
entre archivos lo decide el compilador: todos los SyncVar van en el archivo principal.
`check-repo.ps1` también lo detecta, y `Tools/partir-clase.py` nunca los mueve.

**`NetworkAnimator` manejado por el server no llega a los clientes en headless.** Las
animaciones se disparan desde el lado cliente, en `Action.OnStartClient`.

**Componentes vestigiales de NGO.** El port dejó `NetworkIdentity` y `NetworkTransform` de NGO
que Mirror ignora en silencio: el server mueve el objeto y el cliente no ve nada. No aparecen
como script faltante porque el paquete de NGO sigue en `Library/PackageCache`. Hay un audit en
el menú `Boss Room / Mirror Audit / Run Full Audit`.

**Mirror limpia los handlers del cliente en cada desconexión.** `NetworkClient.Shutdown()` hace
`handlers.Clear()` y `ClearSpawners()`. Cualquier cosa registrada fuera de `RegisterClientMessages`
tiene que re-registrarse al arrancar el cliente, o la segunda partida del proceso queda muda y el
cliente se desconecta solo con `Unknown message id` — que se lee como problema de red y no lo es.

**El `connectionId` de Mirror no sirve para identificar al cliente a sí mismo.** En un cliente
remoto `LocalConnectionId` es siempre `0`. Para que un cliente se reconozca en una lista, usar el
**PlayerId** del master server.

---

## Editar assets

**Con Unity abierto, editar un `.prefab`, `.asset` o `.unity` en disco no llega al build.** Unity
serializa su copia en memoria y pisa el disco. Preferir siempre un fix en C# que resuelva el valor
en runtime desde una fuente única. Si hay que tocar el asset igual: cerrar Unity antes, o
`Reimport` sobre el asset.

**Los pases de Editor son destructivos.** Guardan "backups" en ScriptableObjects, y un assembly
roto ya los vació una vez, dejando que un pase grabara el estado equivocado como original. Reglas:
nunca re-correr un pase para "arreglar" algo si su backup puede estar vacío, y que el prefab —no el
backup— sea el testigo de si el pase ya se aplicó. Los dos pases con backup en ScriptableObject
ahora se niegan a correr si el asset existe pero llegó vacío, que es la firma exacta de ese modo
de falla.

Cuál corre cuándo, en qué orden y cuáles no se llevan bien está en
[`docs/EDITOR-PASSES.md`](docs/EDITOR-PASSES.md). El resumen: los pases de `Style` son un
pipeline numerado del 1 al 10, y hay **dos** que reescriben la forma del cuerpo
(`CharacterSilhouettePass` y `BodyProportionPass`) que se pisan entre sí.

---

## Convenciones

- Los `.meta` viajan **siempre** con su archivo. Mover un `.cs` sin su `.cs.meta` cambia el GUID y
  rompe cada prefab y escena que lo referencia. `check-repo.ps1` lo detecta.
- Un tipo de cambio por commit: no mezclar mover archivos con editar código.
- Si cambió C# del servidor, hace falta **rebuild + redeploy del DS** para probarlo. Incluso un
  cambio que no toca serialización.
- El código y los comentarios nuevos van en español, como el resto del proyecto.

---

## Sumar contenido

Un poder o un héroe nuevo no es un archivo: son varias cosas que tienen que quedar alineadas, y
media alineación no da error — da un botón que no hace nada o un personaje que muere y no vuelve.
Las dos listas están escritas:

- [`docs/AGREGAR-PODER.md`](docs/AGREGAR-PODER.md)
- [`docs/AGREGAR-HEROE.md`](docs/AGREGAR-HEROE.md)

Las dos empiezan por lo mismo: el `.asset` lo escribe **el Editor**, no un editor de texto, y
todo número de balance que importe vive en código (`HeroBalance`, `DeathmatchRules`).

---

## Master server

```
cd master-server
docker compose up -d                              # API en :8001, Mongo en :27018
.venv-test/Scripts/python.exe -m pytest            # tests
```
