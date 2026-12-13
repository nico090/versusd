# Agregar un poder

Un poder nuevo no es un archivo: son **cinco cosas que tienen que estar alineadas** y que,
hechas a mano, es facil dejar a medias. Media alineacion no da error: da un boton que no hace
nada, o una accion que el servidor ejecuta y el cliente no ve.

Las cinco:

1. Una clase `Action` en C# que implemente el comportamiento.
2. Un `.asset` con su configuracion.
3. Ese asset en la lista de prototipos de `GameDataSource` — **de ahi sale el `ActionID`**, y
   una accion que no esta en la lista no se puede pedir por red.
4. Ese asset en un slot de skill de un `CharacterClass`.
5. Un piso de cooldown en `HeroBalance`, si es un poder de heroe.

El precedente completo es
[`NewPowersInstaller`](../com.unity.multiplayer.samples.coop/Assets/Scripts/Editor/Passes/Content/NewPowersInstaller.cs),
que instalo los tres poderes agregados (Twisting Slash, Meteor, Frost Nova). Cuando dudes de
como se hace un paso, ahi esta hecho tres veces.

---

## Por que no se escribe el `.asset` a mano

Esta es la razon por la que este documento existe y no dice simplemente "crea el asset desde el
menu Create":

> Con Unity abierto, editar un `.asset` en disco **no llega al build**. El Editor sirve su copia
> cacheada y la vuelve a escribir encima. Ademas los assets de `GameData/` estan en Git LFS.

Asi que el asset lo tiene que escribir **el Editor mismo**, via `AssetDatabase`. En la practica
eso significa: escribis un pase de Editor que lo crea, corres el pase una vez, y el asset queda.
Es mas trabajo que tipear YAML, pero es la unica forma en que el valor llega al servidor
dedicado. Lo mismo vale para modificar un poder existente.

**Alternativa sin asset:** las armas de fuego de la extraccion (`FirearmAction`) no tienen
`.asset`. `GameDataSource.BuildActionIDs` las crea con `ScriptableObject.CreateInstance` al final
de la lista, siempre en el mismo orden, y cada una arma su `ActionConfig` en codigo. Sirve para
un poder que no necesita prefabs de VFX ni estar en un slot de `CharacterClass`; no saltea los
pasos 1 (el logic), 2 (la clase) y 7 (los bots).

Corolario: **todo numero de balance que importe de verdad vive en codigo**, no en el asset. Ver
`HeroBalance` y `DeathmatchRules`, y el paso 5 de abajo.

---

## Los pasos

### 1. ¿Hace falta un `ActionLogic` nuevo?

Solo si el comportamiento no existe todavia. Antes de agregar uno, mira la lista: `Melee`,
`LaunchProjectile`, `ChargedLaunchProjectile`, `RangedFXTargeted`, `AoE`, `Trample`,
`ChargedShield`, `StealthMode`, `DashAttack`, `SpinAttack`, `MeteorStrike`, `FrostNova`. Un
poder nuevo que dispara un proyectil distinto es un `.asset` nuevo, no un logic nuevo.

Si hace falta, **el valor va al final del enum**:

```csharp
// NOTE: new values go at the END. ActionLogic is serialized by index in the Action
// .asset files (Logic: 7 is AoE, and so on), so inserting a value in the middle would
// silently re-point every existing action at the wrong logic.
```

Insertar en el medio no falla: re-apunta en silencio cada accion existente al logic equivocado.

### 2. La clase `Action`

Subclase de `Action`, en `Gameplay/Action/ConcreteActions/`. Lo importante del port a Mirror:

- `OnStart` / `OnUpdate` corren en el **servidor**. Ahi va el daño, el movimiento y el estado.
- **Las animaciones se disparan desde `OnStartClient`**, no desde el servidor. Un
  `NetworkAnimator` manejado por el server no llega a los clientes en headless — es una de las
  trampas listadas en [`CLAUDE.md`](../CLAUDE.md), y ya esta resuelta centralmente en el
  `Action.OnStartClient` base para los triggers comunes.
- Si el poder daña, pasa el daño por `HeroBalance.ScaleDamage`, que es donde se aplica el
  multiplicador por clase.

### 3. El `.asset`, desde un pase de Editor

Copia la forma de `NewPowersInstaller.CreateOrUpdate`: crea si no existe, **actualiza en el
lugar si existe** (asi el pase se puede correr de nuevo sin duplicar), y pone el `ActionConfig`
completo.

Dos campos que se olvidan y se notan tarde:

- **`Anim` y `AnimAnticipation`.** Un nombre de trigger inventado da un poder que funciona
  mecanicamente y no anima nunca. Los dos que todos los animators de heroe tienen seguro son
  `Attack1` y `AnticipateMove`.
- **`Icon`.** La barra de acciones dibuja `Config.Icon`; en null queda un boton vacio que
  parece roto. `HeroIconPass` genera iconos propios; hasta que exista arte, prestar el de otra
  skill de la misma clase es lo que hizo el instalador.

### 4. Registrarlo en `GameDataSource`

El asset tiene que entrar en el array `m_ActionPrototypes` del prefab
`Assets/Prefabs/GameDataSource.prefab`. `BuildActionIDs()` recorre ese array en `Awake` y le
asigna a cada prototipo su `ActionID`, que es el numero que viaja por la red.

Sin este paso el poder **no se puede pedir**: `ActionRequestData` viaja con un ID que del otro
lado no resuelve. Como todo lo demas, la escritura la tiene que hacer el Editor — el instalador
lo hace con `SerializedObject` sobre el prefab.

### 5. Asignarlo a un `CharacterClass`

`CharacterClass` tiene tres slots y **cada uno lo lee alguien distinto**:

| Slot | Como se dispara |
|------|-----------------|
| `Skill1` | El ataque basico: **click izquierdo**, y el fallback de los bots. |
| `Skill2` | El poder de la clase: **click derecho**, y lo primero que prueban los bots. |
| `Skill3` | El truco situacional: solo desde la barra de acciones. |

Los tres aparecen en la barra (`HeroActionBar`: basico, especial 1, especial 2), asi que en
mobile los tres son tocables. Tambien los leen `UICharSelectClassInfoBox` (los iconos que se ven
al elegir personaje), `AttackAIState` (los NPC) y `WarmupTutorial`, que solo enseña los slots
que la clase realmente define.

### 6. El piso de cooldown

Si es un poder de heroe, agregarle un piso en `HeroBalance.GetReuseTime` — y una duracion en
`GetDuration` si el poder puede quedar corriendo. No es opcional por la misma razon de siempre:
el `ReuseTimeSeconds` del asset puede no llegar al build, y un poder de control o de burst que
vuelve al instante es el peor modo de falla posible.

Los tres poderes agregados tienen 9, 14 y 16 segundos por ese motivo.

Si el poder termina siendo **cancelado** como parte de su uso normal —como el sigilo, que
termina al atacar— agregalo a `HeroBalance.KeepsCooldownOnCancel`, o su cooldown se borra cada
vez y el piso no aplica nunca.

Y escribi el test: `ActionCooldownTests` corre sin Unity y es donde se ve que el piso existe.

### 7. Que los bots lo sepan usar

`BotBrain.ChooseSpecialSkill` elige entre `Skill2` y `Skill3` por rango y cooldown, asi que un
poder en un slot ya entra solo. Lo que **no** entra solo es el llenado de la request:
`BotBrain.PlaySkill` tiene un `switch` por `ActionLogic` que copia lo que hace
`ClientInputSender.PopulateSkillRequest` —un proyectil necesita `Direction`, un AoE de piso
necesita `Position`—. Si agregaste un `ActionLogic` nuevo en el paso 1, agregalo a ese switch
tambien, o el bot va a pedir el poder con los campos vacios.

---

## Verificar

```powershell
pwsh Tools/check-compile.ps1
pwsh Tools/run-tests.ps1
```

Despues, en el Editor: correr el pase, confirmar que el asset existe con los valores esperados,
y jugar. Si el poder toca codigo de servidor —lo toca— hace falta **rebuild y redeploy del
servidor dedicado** para probarlo de verdad: como host P2P varias de las trampas de Mirror no se
ven. El checklist esta en [`SMOKE.md`](SMOKE.md).
