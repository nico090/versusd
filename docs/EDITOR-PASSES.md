# Los pases de Editor

Veinte scripts bajo `Assets/Scripts/Editor/` que **mutan assets en disco**. Ninguno corre
solo: todos se disparan desde el menú. Este documento dice cuál corre cuándo, qué toca cada
uno y cuáles no hay que correr juntos.

Antes de correr cualquiera, leer la sección *Editar assets* de [`CLAUDE.md`](../CLAUDE.md):
con Unity abierto, un pase escribe sobre su copia en memoria, no sobre lo que vos veas en
disco.

---

## Dónde vive cada cosa

| Carpeta | Qué hay |
|---------|---------|
| `Editor/Build/` | `BuildHelpers`, `SceneBootstrapper`. Se usan siempre; no tocan prefabs. |
| `Editor/Tools/` | `MirrorPortAudit`, `ResaveAllScenes`, `BakingMenu`. Diagnóstico y utilidades. |
| `Editor/Passes/Restyle/` | El pipeline de estilo. Doce archivos, todos destructivos. |
| `Editor/Passes/Content/` | `NewPowersInstaller`, `HeroIconPass`. Agregan contenido nuevo. |
| `Editor/Passes/Fixes/` | `NpcScoringFixPass`. Un arreglo puntual con su revert. |

---

## El pipeline de estilo

Los pases de `Boss Room / Style` están numerados del 1 al 10 y **el orden importa**. No es
cosmético: correrlos desordenados no da error, da un resultado peor en silencio. Las razones
están en el comentario de `FullRestyleButton`, y son tres:

- Los materiales se colorean **antes** de asignarse, o los personajes reciben las versiones
  planas viejas.
- Las armas se cambian **antes** de generar el neón, porque el trim se construye a partir de
  los bounds de la malla que esté puesta en ese momento.
- El equipo va **después** del pase de siluetas, porque el escalado de cascos y hombreras se
  resuelve contra la escala acumulada de los huesos, que las siluetas cambian.

Por eso existe `★ DO EVERYTHING`, que corre los siete pasos que necesita en el orden correcto.
Todo lo que llama es idempotente y recalcula desde los originales grabados, así que apretarlo
varias veces converge en vez de acumular.

| # | Menú | Script | Toca |
|---|------|--------|------|
| 1 | Add Emission To Cyberpunk Materials | `CyberpunkMaterialPass` | El set de materiales Cyberpunk |
| 2 | Assign Cyberpunk Materials To Characters | `CyberpunkMaterialPass` | Prefabs de personaje |
| 3 | Swap Weapons To Viking Models | `CyberMedievalModelPass` | Mallas y materiales de armas |
| 4 | Add Neon Trim To Weapons | `CyberMedievalModelPass` | Mallas generadas de trim |
| 5 | Re-proportion Characters | `CharacterSilhouettePass` | **Escalas de hueso** |
| 6 | Add Shoulder Pads, Helmets And Wings | `HeroGearPass` | Jerarquía de los prefabs |
| 7 | Cyberpunk Post FX | `CyberpunkPostFxPass` | Assets de URP y el VolumeProfile |
| 8 | Swap Heads To KayKit Models | `KayKitHeadPass` | Cabezas de héroes y enemigos |
| 9 | Split Variant Materials | `VariantMaterialSplitPass` | Un material compartido entre gemelos |
| 10 | ~~Restyle UI Textures~~ (retirado) | `UiTextureRestylePass` | Sprites de UI del sample |
| 11 | Toon Post FX (colores de Caminito) | `ToonPostFxPass` | El VolumeProfile compartido |

`DO EVERYTHING` corre 1, 2, 5, 3, 4, 6 y 7. Los pasos **8, 9, 10 y 11 se corren a mano**: no
están en el botón.

El **11** es el look toon con los colores de Caminito (saturación alta, sombras azuladas, luces
de sol, sin grano ni aberración) y va **después** del 7, porque los dos escriben el mismo perfil
y gana el último. Antes de tocar nada guarda un `_toon_postfx_backup_<fecha>.json` al lado de la
carpeta del proyecto, y si no lo puede escribir no toca nada. `Revert Toon Post FX...` pide cuál
backup usar: el de la **primera** corrida es el estado anterior. El resto del estilo (UI toon,
tinte de barra, bufanda, cancha, tribuna) vive en
runtime y no necesita ningún pase.

El **10** está retirado: los PNG de `Assets/Textures/UI` ahora los dibuja
`Tools/ui-textures/redondear.py` (redondos, planos, paleta de `docs/ARTE.md`), y el pase pintaría
encima el violeta viejo. El menú pide confirmación antes de correr. Para rehacer los PNG:
`git checkout -- com.unity.multiplayer.samples.coop/Assets/Textures/UI` y volver a correr el
script (extrae los glifos de los PNG viejos, así que no se corre sobre su propia salida).

Apoyos que no son pasos: `HeroAccentPalette` es el único lugar donde se definen los colores de
acento, y `WeaponPlacementStore` guarda la colocación de armas hecha a mano y la trata como
autoritativa — por eso el swap de armas no pisa lo que moviste vos.

---

## La trampa: siluetas contra proporciones

Hay **dos** pases que reescriben la forma del cuerpo y no se llevan bien:

- **`CharacterSilhouettePass`** (paso 5) reescribe escalas de hueso, y es el que corre
  `DO EVERYTHING`.
- **`BodyProportionPass`** (`Style / Match Body Proportions To Tank`) iguala todos los cuerpos
  al del Tank sin cambiar el tamaño de lo que llevan en la mano.

El diálogo de `DO EVERYTHING` lo avisa con todas las letras: el paso 5 **no** respeta las
proporciones ajustadas a mano. Si ya corriste `BodyProportionPass` y querés restylear igual,
la salida es correr los pasos numerados de a uno y saltear el 5.

`BodyProportionPass` escribe un backup JSON nuevo y con fecha en cada corrida, y aborta si no
lo puede escribir. Es el pase que mejor se porta de los tres que tocan huesos.

---

## Backups: la regla dura

`CharacterSilhouettePass` y `CyberMedievalModelPass` guardan lo que pisan en un
ScriptableObject:

- `Assets/Prefabs/CharGFX/SilhouetteBackup.asset`
- `Assets/Prefabs/CharGFX/ModelSwapBackup.asset`

Esos assets son lo único que hace posible el Revert, y una vez se perdieron. El modo de falla
es feo porque no parece una falla: si el assembly de Editor está roto cuando Unity deserializa
el asset, el archivo sigue existiendo pero llega **vacío**. El pase entonces no encuentra la
entrada del prefab, la crea, y graba el estado *ya restyleado* como si fuera el original. No
tira ningún error. Lo descubrís cuando querés revertir y el revert te deja donde estabas.

Desde entonces los dos pases **se niegan a correr** si el backup existe en disco pero no tiene
entradas. Si te topás con ese mensaje:

1. Confirmá que el assembly de Editor compila — `pwsh Tools/check-compile.ps1`.
2. Si el prefab ya está en estado stock, borrá el `.asset` a mano y dejá que el pase lo vuelva
   a crear.
3. Si no lo está, el original está en el historial de git, no en el backup.

Y la regla general, que vale para cualquier pase nuevo: **el testigo de si un pase ya se
aplicó es el prefab, no el backup.**

---

## Los que no son pases de estilo

- **`NewPowersInstaller`** (`Actions / Install New Powers`) crea los assets de las tres
  habilidades agregadas: Twisting Slash del Rogue, Meteor del Mage y Frost Nova del Tank.
- **`HeroIconPass`** (`Actions / Generate Icons For New Powers`) les dibuja íconos propios y
  se los asigna, reemplazando los prestados de otras skills. Va después del instalador.
- **`NpcScoringFixPass`** (`Fixes / Enable NPC Kill Scoring`) le pone a los enemigos menores el
  componente que hace que matarlos sume puntos. Tiene revert.
- **`MirrorPortAudit`** (`Mirror Audit / Run Full Audit`) es **read-only**: busca los restos
  del port de NGO, sobre todo `NetworkIdentity` vestigiales, que en servidor dedicado fallan
  con "Spawn scene object not found". No modifica nada; se puede correr cuando sea.
- **`ResaveAllScenes`** (`Utilities / Resave All Scenes`) abre y guarda todas las escenas para
  que Mirror asigne sceneIds estables. Se corre cuando aparece el error de build que lo pide.
- **`BakingMenu`** (`Lighting Setup / …`) configura luces y probes antes de un bake.

---

## Lo que este documento no dice

Cuál de los pases de estilo **ya está aplicado** en los prefabs de hoy. No se puede afirmar
desde el código: los pases son idempotentes y re-ejecutables por diseño, así que su existencia
no prueba nada en un sentido ni en el otro. El prefab es el testigo, y para leerlo hace falta
el Editor abierto.
