# Agregar un heroe

Un heroe es una **clase** (`CharacterTypeEnum` + `CharacterClass`) y uno o mas **avatares**
(`Avatar`, que es la clase mas su representacion grafica). Los cuatro que existen tienen dos
avatares cada uno —`TankBoy` y `TankGirl`, etc.—, y en CharSelect **cada asiento es un avatar**,
no una clase: por eso hay ocho asientos y cuatro clases.

Antes de empezar, lee [`AGREGAR-PODER.md`](AGREGAR-PODER.md): un heroe sin poderes propios es un
reskin, y los poderes tienen su propia lista de cosas que alinear.

---

## Lo que hay que tocar

| # | Que | Donde |
|---|-----|-------|
| 1 | El valor del enum | `CharacterTypeEnum.cs` |
| 2 | El `CharacterClass` | `GameData/Character/<Nombre>/<Nombre>.asset` |
| 3 | Los tres poderes | `GameData/Action/<Nombre>/` |
| 4 | El o los `Avatar` | `GameData/Avatars/` |
| 5 | El registro de avatares | `GameData/Systems/AvatarRegistry.asset` |
| 6 | Los asientos de CharSelect | escena `CharSelect.unity` |
| 7 | HP y multiplicadores | `HeroBalance.cs` |
| 8 | Velocidad, si difiere | `ServerCharacterMovement.GetClassSpeedMultiplier` |
| 9 | Anuncios de muerte | `UIMessageFeed` |
| 10 | Gusto de los bots | `BotProfile.PreferredClasses` |

Los pasos 2 a 6 son assets y escena: **los escribe el Editor**, no un editor de texto. La razon
esta en [`CLAUDE.md`](../CLAUDE.md) y se repite en `AGREGAR-PODER.md` — con Unity abierto, lo que
escribas en disco lo pisa la copia en memoria.

---

## 1. El valor del enum

```csharp
public enum CharacterTypeEnum
{
    //heroes
    Tank, Archer, Mage, Rogue,
    //monsters
    Imp, ImpBoss, VandalImp
}
```

**El valor nuevo va al final.** El enum se serializa por indice en los `.asset`, igual que
`ActionLogic`: meter un heroe entre `Rogue` e `Imp` convierte en silencio a cada imp del proyecto
en otra cosa. Que los heroes queden separados de los monstruos en la lista es cosmetico; la
integridad de los assets no lo es.

Ojo con los `switch` que enumeran heroes uno por uno. Hoy son dos y los dos importan:

- `ServerBossRoomState.OnLifeStateChangedEventMessage` decide **quien respawnea**. Un heroe que
  no este en esa lista muere y no vuelve.
- `UIMessageFeed` decide **que muertes se anuncian**. Un heroe ausente muere en silencio.

`DeathmatchScoring` no necesita tocarse: distingue jugador de NPC por `VictimIsNpc`, no por tipo,
asi que el heroe nuevo puntua bien desde el primer partido. Hay un test que lo fija.

## 2. El `CharacterClass`

`Create > GameData > CharacterClass`, en `GameData/Character/<Nombre>/`. Campos que importan:
`CharacterType` (el valor nuevo), `Skill1..3`, `BaseHP`, `Speed`, `IsNpc` en false, y
`DisplayedName` con los dos banners de clase, que son lo que se ve en CharSelect.

`BaseHP` es un `IntVariable`, un ScriptableObject compartido — no un numero suelto. Si le pones
el de otra clase, las dos comparten vida.

## 3. Los poderes

Tres, uno por slot. Como se hace cada uno esta en [`AGREGAR-PODER.md`](AGREGAR-PODER.md); lo que
no se puede saltear es que **los tres tienen que estar en la lista de prototipos de
`GameDataSource`**, o no se pueden pedir por red.

Se puede empezar reusando los poderes de otra clase para ver al heroe caminando, y recien despues
darle los propios.

## 4. El o los `Avatar`

`Create > Avatar`, en `GameData/Avatars/`. Un `Avatar` es un `GuidScriptableObject`: su identidad
es un GUID que viaja por la red, asi que **duplicar el asset de otro avatar sin regenerar el GUID
crea dos avatares que el registro no puede distinguir**.

Cuatro campos:

- `CharacterClass` — el del paso 2.
- `Graphics` — el prefab que se instancia bajo el `Animator` del jugador
  (`ClientPlayerAvatarNetworkAnimator`). Tiene que traer su propio `Animator` con los triggers
  que usan las acciones: como minimo `Attack1` y `AnticipateMove`.
- `GraphicsCharacterSelect` — la version para la vitrina de CharSelect.
- `Portrait` — el retrato del HUD.

**Trampa del port:** si el prefab de graficos salio de un paquete viejo, revisalo con
`Boss Room / Mirror Audit / Run Full Audit`. Un `NetworkIdentity` o un `NetworkTransform` de NGO
sobreviviente no da error — Mirror lo ignora y el personaje no se mueve del lado del cliente.

## 5. El registro

Agregar el avatar al array de `GameData/Systems/AvatarRegistry.asset`. Sin esto,
`NetworkAvatarGuidState.RegisterAvatar` loguea `"Avatar not found!"` y el jugador aparece sin
cuerpo; y `GetRandomAvatar` —que es lo que usan los bots y el que entra sin elegir— nunca lo va
a proponer.

Detalle util del port: el GUID viaja en un `[SyncVar(hook = ...)]`, y **los hooks no corren en el
servidor dedicado**. Que igual funcione se debe a que `RegisteredAvatar` resuelve el avatar de
forma perezosa la primera vez que alguien lo pide. Si escribis codigo nuevo que dependa del
avatar, pedilo por esa propiedad y no te cuelgues del hook.

## 6. Los asientos de CharSelect

En la escena `CharSelect.unity`:

- Sumar el avatar al array `AvatarConfiguration` de `NetworkCharSelection`.
- Sumar un `UICharSelectPlayerSeat` a la lista de `ClientCharSelectState`.

**Los indices tienen que coincidir**: `ClientCharSelectState` resuelve la clase del asiento con
`AvatarConfiguration[seatIdx]`. Desalineados, la vitrina muestra un personaje y jugas con otro, y
no hay ningun error que lo diga.

## 7. Balance, en codigo

`HeroBalance` es donde estan la vida y los multiplicadores de daño de cada clase, **en codigo y
no en el asset**, porque el valor del asset no llega confiablemente al build del servidor
dedicado. Un heroe sin entrada en `GetMaxHitPoints` cae al `BaseHP` de su asset, que es
exactamente el valor que puede no llegar.

Los numeros actuales — Tank 160 > Rogue 150 > Mage 140 > Archer 135 — son el resultado de un pase
de balance PvP, con el criterio escrito en el propio archivo: en PvP lo que rompe el juego es el
**control** y el **burst**, no el daño plano. Un heroe nuevo empieza dentro de ese rango.

Si ademas se mueve distinto, `ServerCharacterMovement.GetClassSpeedMultiplier`.

## 8. Que los bots lo elijan

`BotProfileLibrary` define perfiles con `PreferredClasses`. Un heroe que no aparece en ninguno se
puede jugar pero nunca se ve del otro lado, que es la mitad de las partidas de prueba.

---

## Verificar

```powershell
pwsh Tools/check-compile.ps1
pwsh Tools/check-repo.ps1
pwsh Tools/run-tests.ps1
```

Despues, en el Editor, en este orden, porque cada paso descarta una causa distinta:

1. **CharSelect**: el asiento nuevo muestra el personaje correcto y su recuadro de clase.
2. **Partida como host**: aparece con el cuerpo bien, camina, ataca, anima.
3. **Muerte y respawn**: muere, sale en el feed, suma puntos al que lo mato, y **vuelve**.
   Es el paso que atrapa el `switch` de respawn olvidado.
4. **Servidor dedicado**, con rebuild y redeploy. Los tres pasos anteriores como host no prueban
   nada sobre el DS: varias de las trampas de Mirror solo fallan ahi.

El checklist completo esta en [`SMOKE.md`](SMOKE.md).
