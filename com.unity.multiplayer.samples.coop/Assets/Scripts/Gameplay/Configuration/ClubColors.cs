using UnityEngine;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// Un equipo: solo los dos colores de su camiseta. <see cref="Name"/> describe los colores
    /// ("Azul y amarillo"), no es el nombre de ninguna barra: el juego no muestra nombres de equipos.
    /// </summary>
    public readonly struct Barra
    {
        public readonly string Name;
        public readonly string Short;
        public readonly Color Primary;
        public readonly Color Secondary;

        public Barra(string name, string shortName, Color primary, Color secondary)
        {
            Name = name;
            Short = shortName;
            Primary = primary;
            Secondary = secondary;
        }
    }

    /// <summary>
    /// Los colores de equipo del juego: las combinaciones clasicas del futbol argentino, sin
    /// nombre. Se elige un par de colores, no una barra.
    /// </summary>
    /// <remarks>
    /// <para>Ni nombres (ni inventados), ni escudos, ni apodos reconocibles de barras reales: las barras
    /// reales tienen causas penales y personas identificables, y los escudos son marcas. Una
    /// combinacion de dos colores no es de nadie, y es lo que hace que una tribuna se lea como
    /// argentina.</para>
    ///
    /// <para>Cada jugador queda en una barra segun su numero de jugador (P1, P2...), asi el
    /// servidor y todos los clientes coinciden sin sincronizar nada nuevo.</para>
    /// </remarks>
    public static class ClubColors
    {
        static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        /// <summary>Azul y oro.</summary>
        public static readonly Barra AzulAmarillo = new Barra("Azul y amarillo", "AZA", Hex(0x0B3D91), Hex(0xF2C230));

        /// <summary>Blanco con la banda roja.</summary>
        public static readonly Barra BlancoBandaRoja = new Barra("Blanco y rojo", "BRO", Hex(0xF4F1EA), Hex(0xD7182A));

        /// <summary>Rojo entero.</summary>
        public static readonly Barra Rojo = new Barra("Rojo y blanco", "ROB", Hex(0xC8102E), Hex(0xF4F1EA));

        /// <summary>Celeste y blanco a bastones.</summary>
        public static readonly Barra CelesteBlanco = new Barra("Celeste y blanco", "CEB", Hex(0x6CACE4), Hex(0xF4F1EA));

        /// <summary>Azulgrana.</summary>
        public static readonly Barra Azulgrana = new Barra("Azul y grana", "AZG", Hex(0x1C2C6B), Hex(0xB0122C));

        /// <summary>Rojo y negro.</summary>
        public static readonly Barra RojoNegro = new Barra("Rojo y negro", "RON", Hex(0xD0021B), Hex(0x111111));

        /// <summary>Verde y blanco.</summary>
        public static readonly Barra VerdeBlanco = new Barra("Verde y blanco", "VEB", Hex(0x0E7A3A), Hex(0xF4F1EA));

        /// <summary>Blanco y negro, albinegro.</summary>
        public static readonly Barra NegroBlanco = new Barra("Negro y blanco", "NEB", Hex(0x161616), Hex(0xF4F1EA));

        /// <summary>Todas, en el orden en que se reparten.</summary>
        /// <remarks>
        /// El orden pone primero los pares que mas contrastan entre si, porque en una partida de
        /// cuatro solo se ven las cuatro primeras.
        /// </remarks>
        public static readonly Barra[] All =
        {
            AzulAmarillo,
            Rojo,
            CelesteBlanco,
            VerdeBlanco,
            Azulgrana,
            BlancoBandaRoja,
            RojoNegro,
            NegroBlanco,
        };

        /// <summary>La barra de un indice cualquiera (se envuelve: nunca sale de rango).</summary>
        public static Barra At(int index)
        {
            int count = All.Length;
            return All[((index % count) + count) % count];
        }

        /// <summary>El indice que le toca a quien no eligio: el de su numero de jugador.</summary>
        public static byte DefaultFor(int playerNumber)
        {
            int count = All.Length;
            return (byte)(((playerNumber % count) + count) % count);
        }

        /// <summary>La barra de un jugador segun su numero (0 = P1).</summary>
        public static Barra ForPlayerNumber(int playerNumber)
        {
            int count = All.Length;
            int index = ((playerNumber % count) + count) % count;
            return All[index];
        }

        /// <summary>
        /// El color de la barra que mejor se lee sobre un fondo oscuro: el primario si tiene luz,
        /// si no el secundario. Un azul marino o un negro como texto sobre la HUD no se ven.
        /// </summary>
        public static Color ReadableOnDark(Barra barra)
        {
            return Luma(barra.Primary) >= 0.30f ? barra.Primary : barra.Secondary;
        }

        /// <summary>Indice valido para elegir: menor que la cantidad de barras.</summary>
        public static bool IsValid(int index) => index >= 0 && index < All.Length;

        /// <summary>Luminancia relativa aproximada (Rec. 709), para decidir legibilidad.</summary>
        public static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>El color en hexadecimal para rich text ("RRGGBB").</summary>
        public static string ToHex(Color c) => ColorUtility.ToHtmlStringRGB(c);
    }
}
