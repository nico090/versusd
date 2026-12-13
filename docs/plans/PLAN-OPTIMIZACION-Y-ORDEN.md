# Plan: optimizar el juego y dejar el código ordenado

Escrito el 2026-12-13 sobre la rama `feat/extraction`. El avance se marca en este archivo
(`[x]`) y en los mensajes de commit, que arrancan con `Opt N.M:`.

Mismo criterio que el plan de orden anterior: **cada fase cierra con el juego corriendo**, va de
menor a mayor riesgo, y no se optimiza nada sin medirlo antes y después.

---

## Lo que se midió

| Qué | Dato | Dónde |
|-----|------|-------|
| Trabajo sin commitear | **352 archivos** (194 modificados, el resto nuevos) desde el 2026-12-09 | `git status` |
| Archivos de más de 800 líneas | `ClientInputSender` 1711, `ServerCharacter` 1218, `BotBrain` 1163, `ToonMenuRestyler` 1002, `UIKit` 1000, `ToonMenuSkin` 972, `ClientArenaVisuals` 905, `VestuarioScreen` 855, `ClientBarraTint` 842, `NetworkGameState` 823 | `wc -l` |
| Componentes con `Update`/`LateUpdate` | 76 | grep |
| Búsquedas en toda la escena (`FindObjectsByType`) en runtime | 15 archivos; 6 se repiten cada 0,25-0,5 s | grep |
| Recorridos de `NetworkClient.spawned` por frame o por barrido | 4 (`ClientBarraTint` ×2, `RaidHUD`, `ZoneIndicatorHUD`) | grep |
| `Camera.main` sin cachear | 16 usos | grep |
| SyncVars | `NetworkGameState` 18, `ServerCharacter` 16 | grep |
| Tests | 149 sobre funciones puras, corren sin Unity | `Tools/run-tests.ps1` |
| Finales de línea | mezcla de LF y CRLF: git avisa en ~60 archivos | `git diff --stat` |

Lo que **no** se midió todavía, porque necesita el juego corriendo: ms de CPU y GPU por frame,
draw calls, basura por frame (GC) y uso de red. Por eso la fase 1 es medir.

---

## Fase 0 — Asegurar lo que ya funciona (riesgo nulo, lo más urgente)

Hay cuatro días de trabajo sin commitear, y una pantalla azul ya dejó un archivo en ceros.

- [x] **0.1** `.gitattributes` con `* text=auto` y `*.cs text eol=crlf` (o `lf`, pero uno solo),
  en un commit propio. Corta los avisos de LF/CRLF y los diffs de punta a punta.
- [x] **0.2** Partir lo pendiente en commits por tema, uno por tipo de cambio (regla de
  CLAUDE.md): master server · reglas puras + tests · modos (fútbol, extracción) · arena y
  escenario · personajes y acabado toon · UI y estilo · tienda · relay-only · identidad
  (`Relato`) · docs. Cada uno con `check-compile` y `run-tests` en verde.
  *Hecho así:* master · tools · assets · docs por separado; el código del juego fue en **un**
  commit (`1518aa6`), porque los sistemas se referencian entre sí y partido no compilaba en los
  pasos intermedios.
- [x] **0.3** Sacar del repo `build-server.log` y agregarlo al `.gitignore`.
- [ ] **0.4** Pasar `docs/SMOKE.md` completo (casos 1-26) en un host por relay. Lo que falle
  ahí va antes que cualquier optimización.

**Cierra cuando:** `git status` limpio, rama empujada, smoke en verde.

---

## Fase 1 — Medir (riesgo nulo)

- [x] **1.1** Sumar al panel de diagnóstico (F3, `OnlineDiagnostics`) los contadores de
  `ProfilerRecorder`: ms de CPU del main thread, ms de render, draw calls, batches, triángulos
  y bytes de GC por frame. Funcionan en builds de release, no solo en el Editor.
- [ ] **1.2** Una línea de base por modo (Potrero, Estadio, Puerto) con 4 jugadores + bots, en
  PC y en un Android de gama media. Anotarla en la tabla de abajo.
- [ ] **1.3** Fijar presupuestos. Propuesta: PC 60 fps estables; Android 30 fps con menos de
  250 draw calls; cero GC por frame en partida.

| Escena | PC ms CPU | PC draw calls | Android fps | GC/frame |
|--------|-----------|---------------|-------------|----------|
| Potrero | | | | |
| Estadio | | | | |
| Puerto | | | | |

---

## Fase 2 — CPU del cliente (riesgo bajo)

El patrón que más se repite: cada sistema visual busca por su cuenta a los personajes de la
escena. Un solo registro lo resuelve para todos.

- [x] **2.1** `ClientCharacters` en Gameplay: los `ServerCharacter` se anotan en
  `OnStartClient` y se borran en `OnStopClient`, con eventos de alta y baja. Lo usan
  `ClientBarraTint`, `ClientToonOutline`, `RaidHUD`, `ZoneIndicatorHUD` y `ArenaMapUI`, que hoy
  recorren `NetworkClient.spawned` o llaman `FindObjectsByType` cada 0,25-0,5 s.
- [ ] **2.2** *(Probablemente innecesario después de 2.1: comparar ~10 personajes por frame es
  barato; lo caro era recorrer todo `spawned`. Confirmar con el contador de CPU.)*
  `ClientBarraTint` deja de comparar el estado de cada personaje cada frame: repinta
  cuando cambia la barra, la ropa, el arma o el sigilo (eventos desde las SyncVars, del lado
  cliente, donde los hooks sí corren).
- [ ] **2.3** `UIStyleSweep` y `ToonMenuRestyler`: hoy barren todo TMP, Image y Canvas de la
  escena cada medio segundo. Pasar a un barrido al cargar la escena y otro cuando aparece un
  prefab de UI (o retirarlos, ver 4.2).
- [x] **2.4** ~~Cachear `Camera.main`~~: no hace falta, Unity lo cachea por dentro desde 2020.2. (16 usos) en un helper que se invalida al cambiar de escena.
- [ ] **2.5** Con el contador de GC de la fase 1, eliminar la basura por frame que aparezca
  (strings del HUD armados cada frame, LINQ, closures en `Update`).

---

## Fase 3 — Render (riesgo medio: se ve)

- [ ] **3.1** Escenario de primitivas: el Puerto son unas 210 piezas, cada una con su draw.
  Después de que `ArenaBuilder`/`ClientArenaVisuals` arman la arena, combinar las mallas
  estáticas por material (`StaticBatchingUtility.Combine` o `Mesh.CombineMeshes`).
- [ ] **3.2** *(Los mapas nuevos ya comparten materiales cacheados; el bloque queda solo en
  `ClientArenaRestyle`, que pinta la arena del sample en CharSelect y PostGame.)* Que el
  escenario entre en el **SRP Batcher**: un `MaterialPropertyBlock` por
  renderer lo saca. Para piezas estáticas, cachear un material por color en vez del bloque.
- [x] **3.3** *(Ya estaba: `CBUFFER_START(UnityPerMaterial)` y `multi_compile_instancing` en las cuatro pasadas.)* `VersusD/Toon`: revisar que sea compatible con el SRP Batcher (todo en
  `CBUFFER_START(UnityPerMaterial)`) y sumar `multi_compile_instancing`.
- [ ] **3.4** El contorno duplica los draws de cada objeto. En el celular ya se saca del
  escenario; medir si conviene sacarlo también de los NPC lejanos (LOD por distancia).
- [ ] **3.5** `RequireDepthTexture` en los URP assets (pendiente desde el 2026-12-11): probar
  apagarlo en el perfil de celular y ver si algún material de partículas lo necesita.
- [x] **3.6** *(Ya estaba: `s_Textures`, `s_Materials` y `s_Cubes` son estáticos.)* Texturas procedurales de `ClientArenaTextures`: generarlas una vez por proceso y
  no en cada carga de escena (verificar si ya se cachean).
- [ ] **3.7** Luces de los reflectores: spots reales solo en calidad alta; en baja, emisión.
  *Visto:* en `Mobile_Low` las luces extra ya van por vértice (barato); en `Mobile_Medium` van
  por píxel con hasta 6 por objeto, que es donde pegarían los cuatro reflectores. Medir ahí.

---

## Fase 4 — Orden del código (riesgo bajo si se respeta la regla de los .meta)

- [x] **4.1** Partir los archivos gigantes con `partial class` por responsabilidad. El archivo
  principal conserva su nombre y su `.meta`, así que ningún prefab pierde la referencia:
  - `ClientInputSender` (1711): input de mouse · táctil · apuntado · envío de acciones.
  - `ServerCharacter` (1218): vida y muerte · acciones · equipo y ropa · armas.
  - `BotBrain` (1163): percepción · elección de objetivo · movimiento · uso de poderes.
  - `ClientBarraTint` (842): tinte · bufanda · armas en mano · vistas previas.
  - `NetworkGameState` (823): reloj y fases · fútbol · extracción · equipos.

  *Hecho con `Tools/partir-clase.py`, verificado línea por línea contra HEAD. Los SyncVar se
  quedaron en el archivo principal y en el mismo orden (ver CLAUDE.md).*
- [ ] **4.2** Retirar `ToonMenuRestyler` (1002 líneas) y `UIPaletteRecolor`: quedan porque los
  prefabs del sample todavía dependen de ellos. Hacerlo pantalla por pantalla a medida que se
  rehacen con `UIKit`/`TvGraphics`.
- [x] **4.3** Renombrar `FootballNames` a `Nombres`: ya no es solo fútbol. Es una clase estática
  sin serialización, el rename es seguro.
- [x] **4.4** Limpiar `Tools/`: `generate_cyberpunk_*.py` son del estilo retirado y
  `__pycache__` no va al repo.
- [x] **4.5** *(Regla, no tarea.)* Comentarios heredados en inglés: **no** traducirlos en masa (ensucia el blame). Se
  traducen cuando se toca el archivo.
- [x] **4.6** `check-repo.ps1`: avisa cuando un archivo pasa de 1000 líneas y **falla** con un
  SyncVar en un partial secundario. (Lo de `FindObjectsByType` en `Update` quedó afuera: sin
  parsear C# da demasiados falsos positivos.)

---

## Fase 5 — Red (riesgo medio, necesita DS o relay para probar)

- [ ] **5.1** Revisar intervalos de envío: la pelota y la extracción viajan en
  `NetworkGameState`, que manda todo junto. Si el uso de red de la fase 1 lo justifica, separar
  la pelota en su propio componente con `syncInterval` corto y dejar el resto lento.
- [ ] **5.2** Medir el costo de los bots en el host por relay (son conexiones falsas que corren
  en la máquina del jugador que abre la sala): si pesa, bajar la frecuencia de decisión de
  `BotBrain` en calidad baja.

---

## Fase 6 — Documentación (en curso)

- [x] **6.1** `ARCHITECTURE.md` reescrita: piezas, dueño de cada dato, una partida de punta a
  punta, assemblies, capa visual en runtime, identidad, API y tiempos.
- [x] **6.2** `README.md` de la raíz: qué es el juego en un párrafo y links a ARCHITECTURE,
  DEPLOY y SMOKE.
- [x] **6.3** `docs/DECISIONES.md` (un solo archivo, una sección por decisión) que hoy solo vive en la memoria
  de las sesiones: visual en runtime y no en prefabs · reglas en código y no en `.asset` ·
  relay-only por costo · bots como conexiones Mirror falsas · progreso por relay con topes.
- [x] **6.4** Mover `DEPLOY.txt` de la raíz a `docs/plans/archive/` (DEPLOY.md lo reemplaza).

---

## Identidad argentina: lo que sigue

Hecho el 2026-12-13 (en código, sin ver en el juego): `Relato` con feed variado, gritos de gol,
dobletes y tripletes, arranques y finales por modo, zócalo con titulares de barrio, más trapos y
nombres de sala ("Potrero de Boedo · K7Q2"); bots con apodos de barrio; la pantalla de carga
dice "SALIENDO A LA CANCHA" en vez de "BossRoom"; el tutorial nombra
las zonas como en el cartel (puesto de chori, gas, avalancha, bengalas).

Lo que queda **necesita assets o una decisión**, por eso no se hizo solo:

- **Sonido:** bombo y redoblante en la tribuna, murmullo de cancha, silbato del referí, sirena
  cuando cae la cana. Es lo que más identidad suma y hoy no hay nada propio. Pide elegir packs
  CC0 o grabar.
- **Relator con voz:** los gritos del `Relato` grabados. Pide un actor o síntesis.
- **Carteles fileteados en el mundo:** el fileteado quedó reservado para el escenario (ARTE.md),
  pero todavía no hay ninguno. Kiosco, galpón del Capo, la salida del puerto.
- **Pantalla de carga:** foto de barrio dibujada + un titular del `Relato`.
- **Kiosco y bolso con objetos de barrio:** el botiquín y la manopla del kiosco podrían ser
  "el mate" y "la manopla del Tano": decisión de diseño, porque cambia lo que se compra.
