# Plan: ropa y armas de fuego en la extracción

Estado: **los cinco pasos escritos (2026-12-11); compila y pasan los tests, nada visto en juego.** Pedido del 2026-12-11.

## Avance

- **1 · Datos — hecho.** Catálogos, perfil y endpoints en el master server; 58 tests de pytest pasan.
- **2 · Ropa estética — hecho, sin ver.** `WardrobeRules` (`Garment`, `Outfit`), cuatro SyncVars
  `m_Outfit*` en `ServerCharacter`, `ServerWardrobe` le pide la ropa al master al spawnear (en
  todos los modos; solo en DS), `ClientBarraTint` la dibuja con los colores del club y
  `LocalWardrobe` viste las vistas previas del Vestuario. `KitZone.Rodilla` nueva, para que el
  jogging tape la rodilla. `BolsoUI` tiene pestañas Equipo / Ropa / Armas.
- **3 · Mejoras de la ropa — hecho, sin ver.** Vida máxima, daño recibido, aguante, velocidad y
  tiempo de extracción. La SyncVar `m_OutfitCounts` dice si cuentan (solo extracción). Test
  `WardrobeRulesTests` con "cero fuera de extracción".
- **4 · Armas — hecho, sin ver. Las tres, no solo el revólver.**
  - **Sin `.asset` ni pase de Editor:** `GameDataSource` arma un prototipo `FirearmAction` por
    arma al final de `BuildActionIDs`, en el orden de `WeaponRules.All`, así el ActionID es el
    mismo en cliente y servidor. Todos los números están en `WeaponRules`.
  - `ActionLogic.Firearm` nuevo (al final del enum). El disparo no pasa por la cola
    (`ServerActionPlayer.PlayFirearmAction`): no espera ni corta el ataque del puesto.
  - El servidor gasta la bala (`ServerCharacter.TryConsumeAmmo`: arma, balas y modo extracción),
    resuelve el impacto al disparar y le manda el resultado al cliente, que solo dibuja
    (`ClientFirearmFx`, primitivas).
  - SyncVars `m_Weapon` y `m_Ammo`. El arma la pone `ServerExtractionDirector` con lo que devuelve
    raid-start; los bots en extracción, al azar (la mitad va sin arma).
  - Se dispara con **Q** (la tecla 3 ya era el `Skill3` del puesto), el gatillo derecho del
    joystick o el botón FIERRO en el celular. `MovementHUD` muestra el arma y las balas.
  - El arma se ve en la mano derecha (`ClientBarraTint.Gun`). Puede chocar con el accesorio de
    fútbol que `ClientFootballProps` pone en esa mano: revisar en juego.
  - Daño: revólver 16, escopeta 7 × 5 perdigones, bengala 14 + 5 cada 0,5 s durante 3,5 s. Todo
    por debajo del ataque básico más flojo (22). Test `WeaponRulesTests`.
- **5 · Balance y humo — casos 16 a 26 en `docs/SMOKE.md`.** El balance fino necesita jugarlo.

## Qué se pidió

- En el modo extracción se puede **comprar ropa** que mejora las estadísticas.
- También se pueden comprar **armas de fuego**.
- **La ropa se comparte con los otros modos**, pero ahí es solo estética y no da mejoras.
- **Las armas son solo para la extracción.** En los otros modos no existen.

## Lo que ya hay y se reutiliza

| Pieza | Dónde | Qué aporta |
|---|---|---|
| Kiosco, bolso y equipo | `master-server/app/progression.py` (`CATALOG`, `stash`, `loadout`, `take_loadout`, `settle_raid`) | La compra con guita y la regla "lo que llevás encima se pierde al caer". |
| Reglas del equipo | `Gameplay/Configuration/LoadoutRules.cs` (flags en un byte, `FromIds`) | El patrón de traer ids del master server, convertirlos en flags y aplicarlos en el DS. |
| UI del bolso | `UI/BolsoUI.cs` (oculto para los invitados) | La ventana a la que se le suman pestañas. |
| Ropa visible | `ClientKitTexture`, `ClientHeadwear`, `ClientCharacterLook`, `ClientBarraTint` | Los gorros procedurales ajustados a la cabeza y la tela por zonas del cuerpo. |
| Poderes | `docs/AGREGAR-PODER.md` | La lista de todo lo que tiene que alinearse para que un arma sea una acción. |
| Mira al centro | `ShoulderCamera` + `TryGetCrosshairPoint` | Las armas de fuego apuntan con la cámara al hombro que ya existe. |

## La regla de fondo

**El servidor dedicado decide si algo cuenta, según el modo.** Ni el cliente ni el master
server deciden eso: el master server solo guarda qué tiene y qué lleva puesto cada uno.

- `WardrobeRules.Bonus(ropa, modo)` devuelve **cero fuera de la extracción**. Es función pura y
  tiene test.
- El DS no le da la acción del arma a nadie si el modo no es extracción, aunque venga en el
  equipo. El cliente esconde el botón, pero esa es una ayuda, no la protección.

## 1 · Ropa

**Ranuras:** cabeza, torso, piernas y calzado. Una prenda por ranura.

**Propiedad:** la ropa es **permanente**: se compra una vez y no se pierde al caer.
- Por eso las mejoras son chicas, de +3 a +8 % cada una. El riesgo de la extracción sigue en el
  equipo consumible del bolso.
- Ver la pregunta abierta 1.

**Mejoras** (solo en extracción, en código, en `WardrobeRules`):
- vida máxima;
- velocidad;
- aguante para correr (ya está en `MovementRules`);
- resistencia al daño;
- tiempo de extracción más corto.

Cada prenda toca una o dos de esas.

**Estética:** la prenda se ve en todos los modos.
- En fútbol y en equipos, el color de la prenda se tiñe con el del club, como hoy.
  Así los dos equipos se siguen distinguiendo y nadie se camufla con la ropa comprada.
- Un gorro comprado reemplaza al gorro del puesto que pone `ClientCharacterLook`.

**Red:** una SyncVar `byte` por ranura en `ServerCharacter`, con el id de la prenda (0 = nada).
- Va en todos los modos porque se ve en todos.
- **Nunca bajo `#if`.**
- Los ids se agregan al final y no se reordenan, igual que `LoadoutItems`.

## 2 · Armas de fuego (solo extracción)

**Propiedad:** igual que el equipo del bolso.
- Se compran, se guardan en el bolso y se eligen para entrar.
- **Se pierden al caer**, y vuelven si salís por una salida.
- Ocupan su propio lugar: no compiten con los 2 objetos de `MAX_LOADOUT`.

**En juego:** cada arma es una acción nueva, por la lista de `AGREGAR-PODER.md`.
- Va en un botón extra de la barra (tecla 3 en PC, un botón más en el celular).
- Tiene **munición limitada**, en una SyncVar `byte` que el cliente muestra.
- Sin munición, el botón se apaga.

**Primeras tres armas**, con números en `WeaponRules`:
- **Revólver:** tiro a tiro, preciso, daño medio, 12 balas.
- **Escopeta:** abanico corto, mucho daño de cerca, 6 cartuchos.
- **Bengalero:** proyectil lento que deja fuego en el piso, 3 tiros.

**Balance:**
- Son personajes de cuerpo a cuerpo contra armas de fuego, así que el daño por tiro va por debajo
  del ataque básico del puesto. La ventaja del arma es el alcance, no el daño.
- Los monstruos y el Capo también reciben, y eso hace que valga la pena llevarlas.

**Visual:** el arma en la mano usa el mismo enganche al hueso que la ropa. Arte nuevo según
`docs/ARTE.md`.

## 3 · Master server

- `progression.py`: catálogos `WARDROBE` (ranura, precio, icono) y `WEAPONS` (precio, munición).
  El daño no va ahí.
- El perfil suma:
  - `wardrobe: {owned: [...], equipped: {cabeza, torso, piernas, calzado}}`;
  - `weapon` (el arma elegida para la próxima incursión).
- Endpoints:
  - comprar prenda;
  - equipar prenda, que se puede hacer desde cualquier modo;
  - comprar arma;
  - elegir arma.
- `take_loadout` y `settle_raid` saben del arma: se gasta al entrar y vuelve si se extrae.
- Los invitados no compran ni equipan, igual que con el bolso.
- Tests con pytest para la compra sin plata, prenda inexistente, equipar algo que no tenés y
  arma perdida o devuelta.

## 4 · Cliente

- `BolsoUI` con pestañas: **Equipo** (lo de hoy), **Ropa** y **Armas**.
- La ropa se puede ver puesta en el Vestuario de CharSelect, en cualquier modo.
- La pestaña de armas avisa: "Solo para la extracción".
- En la extracción, la HUD muestra la munición junto al botón del arma.

## Orden de trabajo

1. **Datos:** catálogos y perfil en el master server, con tests. Es la base de todo y no toca Unity.
2. **Ropa estética:** SyncVars de ranura, los cuatro tipos de prenda visibles en todos los
   modos y la pestaña Ropa.
3. **Mejoras de la ropa:** `WardrobeRules` con test de "cero fuera de extracción", aplicado en el DS.
4. **Armas:** una sola arma de punta a punta (el revólver), probada en el DS. Después las otras dos.
5. **Balance y humo:** sumar los casos a `docs/SMOKE.md`.

Cada paso que toque C# del servidor necesita **rebuild + redeploy del DS**. Las SyncVars nuevas
rompen la compatibilidad entre un cliente viejo y un DS nuevo.

## Decisiones (2026-12-11)

1. **La ropa no se pierde al caer.** Es permanente y tiene mejoras chicas.
2. **El arma se suma** al ataque del puesto, en un botón aparte con munición.
3. **Precios:** la ropa cuesta varias incursiones buenas; las armas, menos, porque se pierden.
4. **Los bots llevan ropa y armas** al azar en la extracción.
