namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// Los modos de juego. Se elige en CharSelect y viaja a la arena por <see cref="MatchSettings"/>.
    /// </summary>
    /// <remarks>
    /// Sincronizado como byte por Mirror: agregar un valor al final es seguro, reordenar no lo es,
    /// porque cliente y servidor tienen que estar de acuerdo en el numero.
    /// </remarks>
    public enum GameMode : byte
    {
        /// <summary>Todos contra todos por tiempo, con respawn. El modo original.</summary>
        Deathmatch = 0,

        /// <summary>
        /// Extraccion: una sola vida, se junta botin por la cancha y solo cuenta lo que se saca
        /// por una salida abierta antes de que caiga la cana.
        /// </summary>
        Extraction = 1,

        /// <summary>
        /// Futbol: todos contra todos por la pelota. Solo los goles suman; pelear sirve para sacar
        /// del medio al que la lleva. En el tramo final cada gol vale doble.
        /// </summary>
        Football = 2,
    }

    /// <summary>
    /// Lo que el servidor sabe de la proxima partida antes de que la arena exista.
    /// </summary>
    /// <remarks>
    /// Estatico porque cruza un cambio de escena (CharSelect a la arena) y un proceso de servidor
    /// corre una sola partida a la vez, la misma razon por la que <c>ServerCharacter.MatchWarmup</c>
    /// es estatico. Solo el servidor lo escribe y lo lee: los clientes se enteran del modo por la
    /// SyncVar de <c>NetworkGameState</c>, nunca por aca.
    /// </remarks>
    public static class MatchSettings
    {
        /// <summary>El modo que arranca por defecto si nadie elige otro.</summary>
        public const GameMode DefaultMode = GameMode.Extraction;

        /// <summary>Server-only: modo de la proxima partida.</summary>
        public static GameMode Mode { get; set; } = DefaultMode;

        /// <summary>Duracion de la partida (sin contar el calentamiento) para un modo.</summary>
        public static float DurationFor(GameMode mode) =>
            mode == GameMode.Extraction ? ExtractionRules.RaidDuration : DeathmatchRules.MatchDuration;

        /// <summary>
        /// Segundos restantes en los que la partida entra en su tramo final: kills dobles en el
        /// deathmatch, "cae la cana" en extraccion.
        /// </summary>
        public static float FinalStretchFor(GameMode mode) =>
            mode == GameMode.Extraction ? ExtractionRules.PoliceThreshold : DeathmatchRules.DoubleKillsThreshold;

        /// <summary>Nombre para mostrar del modo.</summary>
        public static string DisplayName(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.Extraction: return "EXTRACCIÓN";
                case GameMode.Football: return "FÚTBOL";
                default: return "TODOS CONTRA TODOS";
            }
        }

        /// <summary>Una linea que explica el modo, para el selector de modo.</summary>
        public static string Pitch(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.Extraction:
                    return "Una sola vida. Juntá botín por la cancha y salí por una salida abierta antes de que caiga la cana.";
                case GameMode.Football:
                    return "Dos equipos, una pelota y dos arcos. Solo valen los goles: las piñas son para sacarle la pelota al otro.";
                default:
                    return "Tres minutos, respawn infinito. Gana el que más puntos tenga cuando suena el silbato.";
            }
        }

        /// <summary>El modo que sigue en el selector: Todos contra todos → Extraccion → Futbol.</summary>
        public static GameMode Next(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.Deathmatch: return GameMode.Extraction;
                case GameMode.Extraction: return GameMode.Football;
                default: return GameMode.Deathmatch;
            }
        }

        /// <summary>True si matar suma puntos en este modo.</summary>
        public static bool KillsScore(GameMode mode) => mode == GameMode.Deathmatch;
    }
}
