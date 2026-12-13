using VersusD.Gameplay.GameplayObjects.Character;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Lo unico que el estado de juego necesita pedirle a los bots.
    /// </summary>
    /// <remarks>
    /// Existe para cortar un ciclo. Los bots usan medio gameplay —personajes, acciones,
    /// configuracion— pero el gameplay tambien los llamaba a ellos en cuatro lugares, y eso
    /// no se puede partir en dos assembly: Unity no compila referencias circulares.
    ///
    /// La implementacion vive en el assembly de bots y se registra sola al arrancar. El
    /// gameplay solo conoce esta interfaz.
    /// </remarks>
    public interface IBotDirector
    {
        /// <summary>Si esa conexion es un bot y no una persona.</summary>
        bool IsBot(ulong clientId);

        /// <summary>Le da cerebro al avatar recien spawneado, si es de un bot.</summary>
        void TryAttachBrain(ulong clientId, ServerCharacter character);

        /// <summary>Los bots entran a elegir asiento y personaje.</summary>
        void BeginCharSelect(ServerCharSelectState charSelectState);

        /// <summary>Se acabo la seleccion: dejar de manejarlos desde esa pantalla.</summary>
        void EndCharSelect();

        /// <summary>
        /// Todos los que estan en la sala se pusieron listos. Si todavia faltan bots, los mete en
        /// ese momento y devuelve true: la sala no se cierra hasta que ellos tambien esten listos.
        /// </summary>
        bool HoldSessionOpen();
    }

    /// <summary>
    /// Punto unico por donde el gameplay habla con los bots.
    /// </summary>
    /// <remarks>
    /// Sin nadie registrado todos los metodos son no-ops y <see cref="IsBot"/> devuelve false,
    /// que es exactamente lo que corresponde: una partida sin bots es una partida de personas.
    /// Eso tambien mantiene al gameplay compilando y corriendo aunque el assembly de bots no
    /// este presente.
    /// </remarks>
    public static class BotDirector
    {
        /// <summary>La implementacion viva. La setea el assembly de bots al arrancar.</summary>
        public static IBotDirector Current { get; set; }

        public static bool IsBot(ulong clientId) => Current?.IsBot(clientId) ?? false;

        public static void TryAttachBrain(ulong clientId, ServerCharacter character) =>
            Current?.TryAttachBrain(clientId, character);

        public static void BeginCharSelect(ServerCharSelectState charSelectState) =>
            Current?.BeginCharSelect(charSelectState);

        public static void EndCharSelect() => Current?.EndCharSelect();

        public static bool HoldSessionOpen() => Current?.HoldSessionOpen() ?? false;
    }
}
