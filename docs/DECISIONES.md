# Decisiones

Por qué el proyecto hace las cosas como las hace. Cada una tiene su motivo y lo que costaría
darla vuelta. Si una se cambia, se tacha acá con la fecha y se escribe la nueva: no se borra.

---

## 1. Lo visual se arma en runtime, no en prefabs ni escenas

**Desde:** antes del 2026-09-01 (restyle de menús), confirmada en cada restyle posterior.

**Qué:** la piel de la UI, el escenario de cada modo, la ropa, el acabado toon y casi todos los
textos se construyen en C# al cargar la escena (`GameBootstrap` instala los sistemas).

**Por qué:** con el Editor abierto, editar un `.prefab`, `.asset` o `.unity` en disco no llega
al build: Unity pisa el archivo con su copia en memoria. Varios arreglos "hechos" no aparecían
en el juego por eso. En código, el valor sale de una sola fuente y siempre llega.

**Lo que cuesta:** no se ve en el Editor sin darle Play, y el trabajo de cada frame lo paga el
cliente (ver el plan de optimización, fases 2 y 3). Los prefabs del sample siguen ahí y hay
que repintarlos (`ToonMenuRestyler`) hasta que se rehagan.

---

## 2. Las reglas y el balance viven en código, no en `.asset`

**Desde:** antes del 2026-09-01 (`DeathmatchRules`, `HeroBalance`).

**Qué:** puntos, tiempos, daño, cooldowns, precios del kiosco y topes viven en clases estáticas
(`*Rules`, `*Balance`). Las armas de fuego ni siquiera tienen `.asset`: `GameDataSource` las
crea en código.

**Por qué:** el mismo motivo que la 1, más uno: el servidor dedicado es otra build, y un número
distinto entre cliente y servidor da bugs que solo aparecen online. Además, una función pura se
testea sin Unity (`Tools/run-tests.ps1`).

**Lo que cuesta:** un diseñador no puede tocar números desde el Inspector.

---

## 3. Todas las salas van por relay; el servidor dedicado está apagado

**Desde:** 2026-12-11.

**Qué:** `MasterServerFacade.RelayOnly = true`. Un jugador hostea y el relay (Light Reflective
Mirror) reenvía el tráfico.

**Por qué:** un contenedor de servidor dedicado por partida consumía demasiado en el VPS.

**Lo que cuesta:**
- El host tiene autoridad: puede hacer trampa. El progreso de la extracción se acota con topes
  en el master (decisión 5).
- El navegador (WebGL) solo sabe entrar a salas dedicadas: hoy no tiene dónde jugar.
- El host paga la CPU de los bots y de la simulación.

**Para volver:** `RelayOnly = false`, rebuild del DS y subir la imagen (ver `docs/DEPLOY.md`).

---

## 4. Los bots son conexiones Mirror falsas

**Desde:** antes del 2026-09-01.

**Qué:** un bot es una conexión más que manda el mismo input que manda un jugador. No hay un
camino de código aparte para "personaje controlado por IA".

**Por qué:** así un bot pasa por las mismas reglas, cooldowns, validaciones y bugs que una
persona. Cualquier arreglo al jugador arregla al bot, y viceversa.

**Lo que cuesta:** un bot no puede hacer trampa para jugar mejor; si se lo quiere más fuerte,
hay que hacerlo decidir mejor (`BotBrain`), no darle más daño.

---

## 5. El progreso por relay lo reporta cada jugador, con topes

**Desde:** 2026-12-11.

**Qué:** sin DS, cada cliente reporta su propia incursión al master (`/profile/me/raid-*`). El
master acota: $4000 por incursión, 30 bajas, mínimo 20 s, una que cuente por minuto.

**Por qué:** el usuario jugó por relay y no se le guardó la plata. Antes solo contaba lo que
reportaba el DS, que nadie puede inventar.

**Lo que cuesta:** se puede hacer trampa, pero acotada. El host nunca reporta por otros: podría
vaciarles el bolso.

---

## 6. Lo argentino va en la voz, no en las banderas

**Desde:** 2026-12-09, ampliada el 2026-12-13.

**Qué:** la identidad está en la paleta de Caminito, el fileteado en los marcos grandes, los
nombres (`FootballNames`), el relato (`Relato`) y los apodos. Nada de clubes, escudos, barras ni
cánticos reales; los equipos son pares de colores sin nombre.

**Por qué:** un juego lleno de chistes y banderas se lee como parodia; uno que *habla* como el
barrio se lee como propio. Y no usar nada real evita problemas con clubes y barras.

**Cómo se aplica:** frases nuevas en `Relato`, nombres de cosas en `FootballNames`, colores en
`UIColors` y `docs/ARTE.md`.

---

## 7. `Gameplay` no se parte más

**Desde:** 2026-09-08 (fase 3 del plan de orden).

**Qué:** acciones y personajes quedan en el mismo assembly.

**Por qué:** son mutuamente recursivos —26 archivos de `Action/` usan `ServerCharacter` y 35 de
afuera usan `Action`— y `CharacterClass` guarda prototipos de `Action`. Partirlos pide
rediseñar, no mover archivos.

**Lo que se hace en cambio:** partir los archivos gigantes con `partial class` (plan de
optimización, 4.1), que ordena sin tocar las flechas entre assemblies.
