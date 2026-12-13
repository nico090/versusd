using UnityEngine;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// Lo que se puede levantar del piso en una partida de extraccion.
    /// </summary>
    /// <remarks>
    /// Sincronizado como byte dentro de <c>LootState</c>: agregar al final, nunca reordenar.
    /// </remarks>
    public enum LootKind : byte
    {
        /// <summary>Un fajo de guita. Lo que mas hay y lo que menos vale.</summary>
        Guita = 0,

        /// <summary>Un talonario de entradas truchas.</summary>
        Entradas = 1,

        /// <summary>Una camiseta de la contra.</summary>
        Camiseta = 2,

        /// <summary>Un bombo. Pesado, ruidoso, vale bien.</summary>
        Bombo = 3,

        /// <summary>
        /// El trapo de la barra rival. El premio gordo: solo lo suelta el Capo.
        /// </summary>
        Trapo = 4,

        /// <summary>
        /// El bolso de alguien que cayo: todo lo que llevaba encima, en una sola pila.
        /// </summary>
        Bolso = 5,
    }

    /// <summary>
    /// Todos los numeros del modo extraccion, en un solo lugar y en codigo.
    /// </summary>
    /// <remarks>
    /// En codigo y no en un ScriptableObject por la misma razon que <see cref="DeathmatchRules"/>:
    /// un asset editado en disco con el Editor abierto no llega al build del servidor dedicado.
    /// </remarks>
    public static class ExtractionRules
    {
        // ── Reloj ─────────────────────────────────────────────────────────────────────────────

        /// <summary>Duracion de la incursion, sin el calentamiento: 8 minutos.</summary>
        public const float RaidDuration = 480f;

        /// <summary>
        /// Segundos restantes en los que "cae la cana": se abren mas salidas y entran mas patovicas.
        /// </summary>
        public const float PoliceThreshold = 90f;

        /// <summary>
        /// Segundos restantes en los que aparece el Capo con el trapo. A mitad de partida y no al
        /// final, para que ir a buscarlo sea una decision y no la ultima jugada desesperada.
        /// </summary>
        public const float CapoSpawnTimeRemaining = 300f;

        /// <summary>
        /// Segundos que se espera, cuando ya no queda ningun jugador humano en la cancha, antes de
        /// cerrar la partida. Corto: nadie quiere mirar a los bots pelearse solos.
        /// </summary>
        public const float EmptyRaidGrace = 3f;

        // ── Botin ─────────────────────────────────────────────────────────────────────────────

        /// <summary>Pilas de botin que hay en la cancha al arrancar.</summary>
        public const int InitialLootPiles = 16;

        /// <summary>Tope de pilas en el piso a la vez, contando los bolsos de los caidos.</summary>
        public const int MaxLootPiles = 28;

        /// <summary>Cada cuanto aparece una pila nueva mientras haya lugar.</summary>
        public const float LootRespawnSeconds = 20f;

        /// <summary>Distancia a la que se levanta una pila caminando por encima.</summary>
        public const float PickupRadius = 1.7f;

        /// <summary>Que tan lejos del centro de la cancha puede caer una pila.</summary>
        public const float LootSpread = 24f;

        /// <summary>Distancia minima entre dos pilas nuevas, para que no se amontonen.</summary>
        public const float LootMinSeparation = 3.5f;

        /// <summary>Probabilidad de que un patovica (imp) suelte guita al caer.</summary>
        public const float NpcDropChance = 0.6f;

        // ── Salidas ───────────────────────────────────────────────────────────────────────────

        /// <summary>Radio de una salida.</summary>
        public const float ExitRadius = 3.2f;

        /// <summary>Segundos que una salida queda abierta.</summary>
        public const float ExitOpenSeconds = 45f;

        /// <summary>Cada cuanto se abre una salida nueva.</summary>
        public const float ExitIntervalSeconds = 40f;

        /// <summary>Salidas abiertas a la vez en el tramo normal.</summary>
        public const int MaxOpenExits = 2;

        /// <summary>Salidas abiertas a la vez cuando cae la cana.</summary>
        public const int MaxOpenExitsWhenPolice = 3;

        /// <summary>
        /// Segundos parado adentro de una salida para salir. Salir del circulo o recibir un golpe
        /// lo reinicia: escapar tiene que ser un riesgo, no un tramite.
        /// </summary>
        public const float ExtractSeconds = 5f;

        /// <summary>Distancia minima de una salida nueva a las otras abiertas.</summary>
        public const float ExitMinSeparation = 14f;

        /// <summary>Que tan lejos del centro se abren las salidas: en los bordes, no en el medio.</summary>
        public const float ExitSpread = 26f;

        /// <summary>Cada cuanto el servidor revisa levantes y salidas.</summary>
        public const float TickSeconds = 0.2f;

        // ── Valores ───────────────────────────────────────────────────────────────────────────

        /// <summary>Valor base de cada tipo de botin, en pesos de juego.</summary>
        public static int BaseValue(LootKind kind)
        {
            switch (kind)
            {
                case LootKind.Guita: return 40;
                case LootKind.Entradas: return 70;
                case LootKind.Camiseta: return 110;
                case LootKind.Bombo: return 180;
                case LootKind.Trapo: return 600;
                default: return 0;
            }
        }

        /// <summary>
        /// Elige que tipo de botin aparece a partir de un numero en [0, 1). Puro: el azar lo pone
        /// quien llama, asi la tabla se puede testear.
        /// </summary>
        public static LootKind RollKind(float roll)
        {
            if (roll < 0.45f) return LootKind.Guita;
            if (roll < 0.75f) return LootKind.Entradas;
            if (roll < 0.93f) return LootKind.Camiseta;
            return LootKind.Bombo;
        }

        /// <summary>
        /// Valor de una pila: el base con una variacion de +-20%, a partir de un numero en [0, 1).
        /// </summary>
        public static int RollValue(LootKind kind, float roll)
        {
            int baseValue = BaseValue(kind);
            float factor = 0.8f + 0.4f * Mathf.Clamp01(roll);
            return Mathf.Max(1, Mathf.RoundToInt(baseValue * factor));
        }

        /// <summary>Nombre para mostrar en la HUD y en el feed.</summary>
        public static string DisplayName(LootKind kind)
        {
            switch (kind)
            {
                case LootKind.Guita: return "Guita";
                case LootKind.Entradas: return "Entradas";
                case LootKind.Camiseta: return "Camiseta";
                case LootKind.Bombo: return "Bombo";
                case LootKind.Trapo: return "Trapo del Capo";
                case LootKind.Bolso: return "Bolso";
                default: return "Botín";
            }
        }

        /// <summary>Color con el que se dibuja cada pila en la cancha.</summary>
        public static Color ColorFor(LootKind kind)
        {
            switch (kind)
            {
                case LootKind.Guita: return new Color(0.42f, 0.86f, 0.46f);
                case LootKind.Entradas: return new Color(0.98f, 0.92f, 0.70f);
                case LootKind.Camiseta: return new Color(0.46f, 0.78f, 0.98f);
                case LootKind.Bombo: return new Color(1f, 0.56f, 0.20f);
                case LootKind.Trapo: return new Color(1f, 0.80f, 0.18f);
                case LootKind.Bolso: return new Color(0.92f, 0.30f, 0.30f);
                default: return Color.white;
            }
        }

        /// <summary>Formato de plata para la HUD: "$1.250".</summary>
        /// <remarks>
        /// El separador de miles se pone a mano y no con una cultura "es-AR": en IL2CPP y en un
        /// servidor con globalizacion invariante esa cultura puede no existir y tirar excepcion.
        /// </remarks>
        public static string FormatMoney(int value)
        {
            bool negative = value < 0;
            string digits = System.Math.Abs((long)value).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var sb = new System.Text.StringBuilder(digits.Length + 4);
            for (int i = 0; i < digits.Length; i++)
            {
                if (i > 0 && (digits.Length - i) % 3 == 0)
                {
                    sb.Append('.');
                }

                sb.Append(digits[i]);
            }

            return (negative ? "-$" : "$") + sb;
        }
    }
}
