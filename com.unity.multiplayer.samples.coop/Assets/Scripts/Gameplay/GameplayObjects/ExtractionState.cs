using System;
using UnityEngine;
using VersusD.Gameplay.Configuration;

namespace VersusD.Gameplay.GameplayObjects
{
    /// <summary>
    /// Una pila de botin en el piso. El servidor escribe, todos leen.
    /// </summary>
    /// <remarks>
    /// Vive en un SyncList de <c>NetworkGameState</c> igual que las zonas, y por la misma razon: no
    /// cuesta un prefab nuevo ni un registro de spawn, que en este proyecto es la diferencia entre
    /// un cambio de codigo y un cambio de asset que el cache del Editor puede revertir callado.
    /// </remarks>
    public struct LootState : IEquatable<LootState>
    {
        public int Id;
        public LootKind Kind;
        public Vector3 Position;
        public int Value;

        public bool Equals(LootState other) =>
            Id == other.Id && Kind == other.Kind && Position == other.Position && Value == other.Value;
    }

    /// <summary>
    /// Donde esta un jugador dentro de una incursion. En deathmatch queda siempre en
    /// <see cref="None"/>, y es asi como la tabla final sabe de que modo viene.
    /// </summary>
    /// <remarks>Sincronizado como byte dentro de <c>ScoreEntry</c>: agregar al final.</remarks>
    public enum RaidStatus : byte
    {
        /// <summary>No es una partida de extraccion.</summary>
        None = 0,

        /// <summary>Adentro, con lo que lleve encima en juego.</summary>
        InRaid = 1,

        /// <summary>Salio por una salida: su botin quedo asegurado.</summary>
        Extracted = 2,

        /// <summary>Cayo peleando: solto el bolso y no vuelve.</summary>
        Down = 3,

        /// <summary>Seguia adentro cuando termino el reloj: lo agarro la cana y perdio todo.</summary>
        Caught = 4,
    }
}
