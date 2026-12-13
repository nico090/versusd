# Biblia de arte — "Potrero y Fileteado"

Una sola línea para todo el juego: el mundo 3D, los personajes y la UI salen de la misma paleta
y las mismas reglas. Si algo nuevo no entra en esta hoja, o se cambia la hoja o se cambia la cosa.

## La idea

Fútbol de barrio argentino contado como **ilustración**: formas simples y redondeadas, color
plano con una sombra suave, luz cálida de tarde. Lo argentino no se pone con chistes ni con
banderas por todos lados: está en la **paleta de Caminito**, en el **fileteado porteño** (volutas
doradas finas, solo en los marcos importantes) y en los objetos del barrio.

Tres palabras para decidir: **cálido, legible, de barrio**. Si algo es frío, se pierde en la
pantalla o parece de fantasía, no va.

## Paleta maestra

| Nombre | Hex | Uso |
|---|---|---|
| Noche | `#0F1A33` | Base de toda la UI. Fondo de paneles. |
| Azul Boca | `#1B3F8B` | Botones secundarios, superficies elevadas. |
| Oro | `#F2B705` | La acción principal, el líder, los goles. **Un oro por pantalla.** |
| Crema | `#F4E9D2` | Texto sobre oscuro, papel del fileteado, líneas de cal. |
| Rojo filete | `#D6382D` | Peligro, daño, tarjeta roja, cuenta regresiva final. |
| Celeste | `#74ACDF` | Información, aliados, agua del puerto. |
| Verde cancha | `#3E9B4F` | Pasto, curación, "listo". |
| Tinta | `#0A0E1A` | Texto sobre oro/crema. Nunca como contorno grueso. |

Las fachadas de Caminito (rosa `#E86A8E`, turquesa `#33C2D1`, naranja `#F28C28`, amarillo
`#F7C948`) son **solo de escenario**: viven en paredes y chapas, no en la UI.

## Mundo 3D

- **Sombreado:** liso, sin texturas fotográficas. Cada material es un color con una variación
  de ruido muy baja (±5 %) para que no se vea de plástico.
- **Luz:** sol cálido bajo de costado (tarde) en el Potrero; reflectores blancos en el Estadio;
  luz de faroles naranja sobre azul noche en el Puerto. El ambiente nunca es negro.
- **Escala:** un personaje mide ~1,8 m. Las coberturas bajas (paredones, pallets) llegan a la
  cintura: se ve por encima de ellas. Las altas (contenedores, autos) tapan.
- **Lectura:** el piso es el color más apagado de la pantalla; las coberturas, un escalón más
  saturadas; los personajes, los más saturados. Así el ojo va primero a los jugadores.

## Personajes

- **Silueta por puesto** (se lee sin color): el Caudillo ancho, el Chucky alto, el Turro
  compacto, el Gacho finito. La silueta manda sobre el color.
- **La camiseta es el equipo**, no la clase: el color principal en el torso, el secundario en
  mangas y medias. Pantalón oscuro para todos, botines negros.
- **Nada de armas de fantasía ni armaduras: lo que se usa en una pelea de barras.** A distancia
  se tira lo que hay en la cancha: el arquero tira **piedras** y el mago **molotovs** (el
  meteoro es una molotov grande). Cuerpo a cuerpo, **palo** (Caudillo, con el bombo de escudo)
  o **cuchillo** (el Gacho). Lo que se tiene en la mano es lo que se tira.
- **El brillo del borde (rim)** es crema en todos los jugadores, para despegarlos del fondo.
  Los referís, de negro con borde amarillo.

## UI

- **Paneles:** Noche al 92 %, esquinas redondeadas de 14 px, filo claro de 1-2 px y sombra suave
  hacia abajo. Sin contornos gruesos de tinta.
- **Fileteado:** volutas doradas finas solo en las **cards grandes** (diálogos, resultados).
  Nunca en botones ni en el HUD de juego.
- **Botones:** primario oro con texto tinta; secundario azul Boca con texto crema; peligro rojo.
  Alto mínimo 56 px, toda la superficie es tocable.
- **Texto:** títulos en mayúscula con espaciado; cuerpo en caja normal. Crema sobre oscuro,
  tinta sobre oro. Nunca texto de color sobre color.
- **HUD de juego:** estilo zócalo de transmisión deportiva: barras horizontales compactas
  arriba (marcador, reloj), nada en el centro de la pantalla salvo los avisos grandes.
- **Una jerarquía por pantalla:** un título, una acción principal en oro, el resto secundario.
- **Letras:** **Anton** para títulos, encabezados, botones principales y el marcador; **Barlow**
  (Regular y SemiBold) para el texto corrido, botones secundarios y etiquetas. Los `.ttf` están en
  `Resources/UI/Fonts` y `UIFonts` arma los assets de TextMeshPro en runtime.
- **Iconos:** **Tabler** (MIT), de trazo parejo, en crema sobre oscuro o tinta sobre oro. Van como
  fuente recortada (`VersusDIcons.ttf`), así que un icono es un carácter más dentro de cualquier
  texto (`UIGlyphs`). Para sumar uno: `Tools/ui-icons/iconos.txt` y correr `subset.py`.
- **Iconos de poderes:** dicen el arma, no la clase: palo `hammer`, piedras `meteor`, molotov
  `bottle`, faca `slice`. El mapa completo está en `UIPowerIcons`.
- **Colores en código:** `UIColors` es la única fuente de la paleta para la UI nueva.

## Cómo se revisa

El arte se arma en runtime, así que se mira con el recorrido automático de capturas:

```
Unity -batchmode -quit -projectPath <copia> -executeMethod VersusD.Editor.Build.ReleaseBuilds.BuildPreviewCommandLine
Builds/Preview/VersusD.exe -artshots <carpeta> -artmode 0|1|2 -screen-width 1600 -screen-height 900 -screen-fullscreen 0
```

Saca el menú, la elección, la partida con HUD, una vista aérea y un primer plano de cada
personaje (`UI/ArtShots.cs`).

## En el juego (como se aplica)

- **Silueta y pelo por puesto:** `ClientCharacterLook` escala la raiz grafica de cada
  personaje (nunca los huesos) y le pone el pelo de la lamina: Caudillo rapado y ancho, Chucky
  alto con rulos, Turro compacto con vincha, Gacho finito con gorro a rayas.
- **Superficies:** `ClientArenaTextures` arma cesped, tierra, adoquin, ladrillo, chapa, tablones,
  asfalto y hormigon a 256 px, sin costura y con mapa de normales sacado del brillo.
- **Letras e iconos en todas las escenas:** `UIStyleSweep` pasa todo TMP a Anton/Barlow y cada
  icono dibujado (`UIIcons`) a su glifo de Tabler, incluidos los prefabs del sample y los textos
  del mundo.

### La UI es una transmisión (dirección A)

Elegida el 2026-12-10 entre tres mockups (A · Transmisión, B · Fileteado, C · Tribuna).
La UI se lee como un partido por TV:

- **Botones** en placa inclinada de esquinas vivas (`ToonMenuSkin.k_Skew`). El primario va en
  oro con letra tinta, el secundario en Azul Boca y el resto en Panel #16244A.
- **Paneles** #16244A con una franja de oro arriba. Sin brillo, sin línea grabada y sin
  volutas: el fileteado quedó para los carteles del mundo.
- **Fondo** Noche con rayas diagonales apenas marcadas, y en el menú principal el zócalo
  "EN VIVO" con consejos (`TransmisionTicker`).
- **HUD**:
  - arriba al centro, el marcador: rótulo rojo del modo y reloj en tinta;
  - a la derecha, la tabla y el feed en placas oscuras;
  - los anuncios, en placa inclinada del color del momento;
  - extracción, en cartel oscuro con filo celeste arriba a la izquierda;
  - en PC el jugador va abajo a la izquierda y los poderes abajo a la derecha. En el celular
    el jugador queda arriba, porque abajo van el joystick y los botones.

Las piezas están en `UI/Style/TvGraphics.cs`.

### La ropa sale de los huesos

El cuerpo de los modelos traía una textura de armadura con circuitos, y el tinte no la volvía
ropa. Ahora `ClientKitTexture` pinta una textura nueva en el espacio UV del torso. A cada
vértice le toca una prenda por el hueso que más lo mueve (`KitZones`):

- la columna es camiseta, del color primario;
- el brazo es manga y la pierna de abajo es media, las dos del color secundario;
- el muslo y la cadera baja son short oscuro;
- el pie es botín negro;
- antebrazo, mano y cabeza son piel, con el tono de cada puesto.

Necesita **Read/Write** en el import de `Models/CharacterSet.fbx`. Sin eso, cae a una camiseta
lisa del color primario y avisa por consola.
