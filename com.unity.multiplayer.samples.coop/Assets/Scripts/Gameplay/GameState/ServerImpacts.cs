using UnityEngine;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.VisualEffects;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Server: donde pega un poder. Un solo lugar para lo que eso le hace al mundo ademas del daño:
    /// la pelota sale despedida (<see cref="ServerFootballDirector"/>) y todos los clientes ven la
    /// explosion (<see cref="ClientMayhem"/>, por <see cref="NetworkGameState.RpcBoom"/>).
    /// </summary>
    public static class ServerImpacts
    {
        /// <summary>Una explosion: area, meteoro, nova, giro, el rayo del mago.</summary>
        public static void Blast(Vector3 centre, float radius, ServerCharacter by, ClientMayhem.Kind kind = ClientMayhem.Kind.Fire)
        {
            ServerFootballDirector.Blast(centre, radius, by);
            Boom(centre, radius, kind);
        }

        /// <summary>Una bala, de la boca del arma a donde termino.</summary>
        public static void Shot(Vector3 origin, Vector3 end, float width, ServerCharacter by)
        {
            ServerFootballDirector.Hit(origin, end, width, by);
            Boom(end, 0.35f, ClientMayhem.Kind.Impact);
        }

        /// <summary>Solo el efecto, sin empujar nada (un proyectil que pega).</summary>
        public static void Boom(Vector3 at, float radius, ClientMayhem.Kind kind)
        {
            var state = NetworkGameState.Current;
            if (state != null && state.isServer) state.RpcBoom(at, radius, (byte)kind);
        }
    }
}
