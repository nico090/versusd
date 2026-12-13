using System.Collections.Generic;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// Los nombres del juego, sin fantasia: clases, poderes y enemigos con nombre de cancha
    /// argentina. Los <c>.asset</c> siguen diciendo "ARCHER" o "Magic Bolt"; esto es lo que se
    /// muestra.
    /// </summary>
    /// <remarks>
    /// En codigo y no en los assets: editarlos con el Editor abierto no llega al build, y asi un
    /// solo lugar decide como se llama cada cosa. Lo que no esta en la tabla se muestra como
    /// viene, asi un poder nuevo nunca queda sin nombre.
    /// </remarks>
    public static class FootballNames
    {
        static readonly Dictionary<string, (string name, string description)> s_Table =
            new Dictionary<string, (string, string)>
            {
                // ── Clases: puestos de la cancha ──────────────────────────────────────────
                { "TANK", ("EL CAUDILLO", null) },
                { "ARCHER", ("EL CHUCKY", null) },
                { "MAGE", ("EL TURRO", null) },
                { "ROGUE", ("EL GACHO", null) },

                // ── El Caudillo ───────────────────────────────────────────────────────────
                { "Battle Hammer", ("Palazo", "Un palazo con todo lo que tenés. Duele.") },
                { "Shield Aura", ("Pared", "Te parás firme y bancás. Mantené apretado para cargar más fuerza.") },
                { "Tank Rush", ("Barrida", "Te tirás en barrida a un punto y te llevás puesto a todo el que esté en el camino, sin que te puedan pegar.") },
                { "Frost Nova", ("Hacer tiempo", "Todos los que tengas cerca quedan congelados un momento, como un equipo que hace tiempo en el final.") },

                // ── El Chucky ─────────────────────────────────────────────────────────────
                { "Ranged Shot", ("Piedrazo", "Le revoleás una piedra al rival.") },
                { "Charged Shot", ("Cascotazo", "Un cascote que cargás: cuanto más lo cargás, más rápido y más fuerte sale.") },
                { "Volley", ("Lluvia de piedras", "Una lluvia de piedras sobre una zona: le pega a todos los que estén ahí.") },

                // ── El Turro ──────────────────────────────────────────────────────────────
                { "Magic Bolt", ("Molotov", "Una molotov que va derecho hacia el cursor y quema a todos los que encuentre.") },
                { "Healing Touch", ("Agüita del masajista", "Te curás con la botellita del masajista.") },
                { "Meteor", ("La grande", "Una molotov grande, revoleada bien alto: tarda en caer, pero cuando cae quema todo alrededor.") },

                // ── El Gacho ──────────────────────────────────────────────────────────────
                { "Shiv", ("Puntazo", "Un puntazo con la faca, por atrás. Lento pero letal.") },
                { "Dashing Strike", ("Gambeta", "Encarás al rival y le pegás. Mientras gambeteás no te pueden tocar.") },
                { "Sneak", ("Desaparecer del partido", "Te volvés invisible para los rivales. Se corta cuando hacés otra cosa.") },
                { "Twisting Slash", ("Bicicleta", "Girás con todo y le pegás a todos los que tengas alrededor.") },

                // ── Comunes ───────────────────────────────────────────────────────────────
                { "Pick Up", ("Levantar", "Levantá algo del piso.") },
                { "Drop", ("Soltar", "Soltá lo que tenés en la mano.") },
                { "Revive", ("Levantar al compañero", "Levantá a un compañero que quedó tirado.") },

                // ── Enemigos: la cana ──────────────────────────────────────────
                { "Imp", ("Policía", null) },
                { "Vandal Imp", ("Policía de choque", null) },
                { "The Boss", ("El Comisario", null) },
            };

        /// <summary>El nombre futbolero de algo, o el mismo texto si no esta en la tabla.</summary>
        public static string Name(string source)
        {
            if (string.IsNullOrEmpty(source)) return source;
            return s_Table.TryGetValue(source.Trim(), out var entry) && entry.name != null ? entry.name : source;
        }

        /// <summary>
        /// La descripcion futbolera de un poder, buscado por su nombre original; si no hay, la
        /// descripcion original.
        /// </summary>
        public static string Description(string sourceName, string sourceDescription)
        {
            if (!string.IsNullOrEmpty(sourceName) && s_Table.TryGetValue(sourceName.Trim(), out var entry) &&
                entry.description != null)
            {
                return entry.description;
            }

            return sourceDescription;
        }
    }
}
