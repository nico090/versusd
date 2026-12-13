using System.Collections.Generic;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// Server-only: el equipo que eligio cada jugador en la sala, para llevarlo a la arena.
    /// </summary>
    /// <remarks>
    /// Estatico por la misma razon que <see cref="MatchSettings"/>: cruza el cambio de escena de
    /// CharSelect a la arena, y un proceso de servidor corre una partida a la vez. Por
    /// <c>PlayerId</c> del master server, que sobrevive a una reconexion; el connectionId no.
    /// Quien no eligio (un bot, o alguien que no toco nada) juega con el de su numero.
    /// </remarks>
    public static class ClubSettings
    {
        static readonly Dictionary<string, byte> s_Choices = new Dictionary<string, byte>();

        /// <summary>Server-only: anota la eleccion. Un indice fuera de rango no se guarda.</summary>
        public static void Set(string playerId, int club)
        {
            if (string.IsNullOrEmpty(playerId) || !ClubColors.IsValid(club)) return;
            s_Choices[playerId] = (byte)club;
        }

        /// <summary>El equipo de un jugador: el que eligio, o el de su numero.</summary>
        public static byte For(string playerId, int playerNumber)
        {
            if (!string.IsNullOrEmpty(playerId) && s_Choices.TryGetValue(playerId, out byte club)) return club;
            return ClubColors.DefaultFor(playerNumber);
        }
    }
}
