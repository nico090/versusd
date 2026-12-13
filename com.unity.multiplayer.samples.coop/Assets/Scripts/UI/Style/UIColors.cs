using UnityEngine;

namespace VersusD.Gameplay.UI.Style
{
    /// <summary>
    /// La paleta "Noche de Caminito" (docs/ARTE.md), elegida en el muestrario de estilo. Toda la
    /// UI nueva lee sus colores de aca y de ningun otro lado.
    /// </summary>
    public static class UIColors
    {
        /// <summary>#0F1A33 — base de toda la UI, fondo de paneles (al 92 %).</summary>
        public static readonly Color Noche = Hex(0x0F1A33);

        /// <summary>#16244A — superficie de un panel sobre la Noche: botones de poder, cards.</summary>
        public static readonly Color Panel = Hex(0x16244A);

        /// <summary>#1B3F8B — botones secundarios, superficies elevadas.</summary>
        public static readonly Color AzulBoca = Hex(0x1B3F8B);

        /// <summary>#F2B705 — la accion principal, el lider, los goles. Uno por pantalla.</summary>
        public static readonly Color Oro = Hex(0xF2B705);

        /// <summary>#F4E9D2 — texto sobre oscuro, lineas de cal.</summary>
        public static readonly Color Crema = Hex(0xF4E9D2);

        /// <summary>#D6382D — peligro, daño, tarjeta roja, cuenta regresiva final.</summary>
        public static readonly Color RojoFilete = Hex(0xD6382D);

        /// <summary>#74ACDF — informacion, aliados.</summary>
        public static readonly Color Celeste = Hex(0x74ACDF);

        /// <summary>#3E9B4F — vida, curacion, "listo".</summary>
        public static readonly Color VerdeCancha = Hex(0x3E9B4F);

        /// <summary>#0A0E1A — texto sobre oro o crema. Nunca como contorno grueso.</summary>
        public static readonly Color Tinta = Hex(0x0A0E1A);

        static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
