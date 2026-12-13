# Retratos del vestuario

Los dibujos de la lámina "VersusD personajes nuevos" (artifact), pasados a PNG para la
pantalla de selección. Los lee `UI/Style/UIRetratos.cs` desde `Resources/UI/Retratos`.

Cada puesto lleva dos archivos `.bytes` (son PNG): el retrato con la ropa de la barra en negro y
una máscara con el peso del color principal (canal R) y del secundario (canal G). El juego pinta
`base + peso × color`.

Para rehacerlos:

```bash
mkdir -p /tmp/retratos && cp ../../com.unity.multiplayer.samples.coop/Assets/Resources/UI/Fonts/Anton-Regular.ttf /tmp/retratos/
node gen.js /tmp/retratos            # 12 html: 4 puestos × (base, principal blanco, secundario blanco)
# cada html a PNG 640×760 con fondo transparente:
chrome --headless=new --default-background-color=00000000 --hide-scrollbars \
  --window-size=640,760 --screenshot=/tmp/retratos/N.png file:///tmp/retratos/N.html
```

Después, por puesto: máscara = (variante − base) promediada en RGB; la base se guarda tal cual.
El orden es Caudillo, Chucky, Turro, Gacho (0 a 3), el mismo de los puestos del vestuario.
