using System;
using System.Collections.Generic;

namespace VersusD.Gameplay.GameplayObjects.Character
{
    /// <summary>
    /// Los personajes que este cliente ve, jugadores y NPC, anotados por
    /// <see cref="ServerCharacter"/> al aparecer y al irse.
    /// </summary>
    /// <remarks>
    /// <para>Antes cada sistema visual los buscaba por su cuenta: unos recorrian
    /// <c>NetworkClient.spawned</c> entero (proyectiles, botin y zonas incluidos) cada frame, otros
    /// llamaban a <c>FindObjectsByType</c> cada medio segundo. Con esta lista se recorren solo los
    /// personajes, y nadie busca en la escena.</para>
    ///
    /// <para>Solo del lado cliente (el host tambien es cliente). En un servidor dedicado headless
    /// queda vacia: ahi no corre <c>OnStartClient</c>.</para>
    /// </remarks>
    public static class ClientCharacters
    {
        static readonly List<ServerCharacter> s_All = new List<ServerCharacter>();

        /// <summary>Todos los personajes vivos en la red de este cliente. No modificar.</summary>
        public static IReadOnlyList<ServerCharacter> All => s_All;

        /// <summary>Se avisa cuando aparece un personaje en este cliente.</summary>
        public static event Action<ServerCharacter> Added;

        /// <summary>Se avisa cuando un personaje se va de este cliente.</summary>
        public static event Action<ServerCharacter> Removed;

        /// <summary>
        /// El personaje que maneja este cliente, o null. No es el player object de la conexion
        /// (ese es el PersistentPlayer): es el personaje propio que no es NPC.
        /// </summary>
        public static ServerCharacter Local
        {
            get
            {
                foreach (var character in s_All)
                {
                    if (character != null && character.isOwned && !character.IsNpc) return character;
                }

                return null;
            }
        }

        internal static void Add(ServerCharacter character)
        {
            // Una entrada destruida sin OnStopClient (cambio de escena brusco, Play sin recarga
            // de dominio) se limpia aca, que es poco frecuente, y no en cada lectura.
            s_All.RemoveAll(c => c == null);
            if (s_All.Contains(character)) return;
            s_All.Add(character);
            Added?.Invoke(character);
        }

        internal static void Remove(ServerCharacter character)
        {
            if (!s_All.Remove(character)) return;
            Removed?.Invoke(character);
        }
    }
}
