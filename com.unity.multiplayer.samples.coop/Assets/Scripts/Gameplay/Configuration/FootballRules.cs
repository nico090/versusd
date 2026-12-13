using UnityEngine;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// Los numeros de la pelota: la que anda suelta por la arena, en los dos modos.
    /// </summary>
    /// <remarks>
    /// En codigo y no en un asset, por la misma razon que <see cref="DeathmatchRules"/>: el
    /// servidor y el cliente tienen que tener los mismos numeros, y un asset editado con el Editor
    /// abierto no llega al build del servidor dedicado.
    /// </remarks>
    public static class FootballRules
    {
        /// <summary>Largo de la cancha en el modo futbol, de arco a arco (con el borde).</summary>
        /// <remarks>Un poco mas que una de futsal: con habilidades y empujones hace falta aire,
        /// pero los dos arcos se tienen que ver desde el medio.</remarks>
        public const float PitchLength = 40f;

        /// <summary>Ancho de la cancha en el modo futbol.</summary>
        public const float PitchWidth = 24f;

        /// <summary>Distancia minima al borde de un punto de aparicion corrido adentro de la cancha.</summary>
        public const float PitchSpawnMargin = 2.5f;

        /// <summary>Radio de la pelota, para dibujarla apoyada en el piso.</summary>
        public const float BallRadius = 0.38f;

        /// <summary>Distancia en el plano a la que un personaje toca la pelota.</summary>
        public const float KickReach = 1.25f;

        /// <summary>Velocidad con la que sale la pelota de un toque.</summary>
        public const float KickSpeed = 11f;

        /// <summary>Tope de velocidad, sumando el envion de quien patea.</summary>
        public const float MaxSpeed = 16f;

        /// <summary>Cuanto del movimiento previo de la pelota sobrevive a un toque.</summary>
        public const float KickCarry = 0.25f;

        /// <summary>Segundos que un mismo personaje espera para volver a tocarla.</summary>
        public const float KickCooldown = 0.3f;

        /// <summary>Frenado por segundo (exponencial). Con 1.1 un tiro rueda unos 10 metros.</summary>
        public const float Friction = 1.1f;

        /// <summary>Debajo de esta velocidad la pelota se queda quieta.</summary>
        public const float StopSpeed = 0.08f;

        /// <summary>Cuanto de la velocidad conserva al rebotar contra una pared.</summary>
        public const float WallRestitution = 0.7f;

        /// <summary>Radio del area de gol, medido desde el centro del arco.</summary>
        public const float GoalRadius = 2.3f;

        /// <summary>Ancho del arco, de palo a palo: el que se dibuja y el que cobra el gol.</summary>
        public const float GoalWidth = 5f;

        /// <summary>Velocidad con que una explosion (area, meteoro, nova, giro) despide la pelota.</summary>
        public const float BlastSpeed = 13f;

        /// <summary>Velocidad con que un golpe cuerpo a cuerpo o un tiro saca la pelota.</summary>
        public const float HitSpeed = 12f;

        /// <summary>Velocidad con que un proyectil (piedra, molotov, bala) empuja la pelota.</summary>
        public const float ProjectileSpeed = 10f;

        /// <summary>Profundidad de la red, detras de la linea de gol.</summary>
        public const float GoalDepth = 1.6f;

        /// <summary>
        /// Jugadores por equipo cuando se juega con bots: el que entra solo juega con dos
        /// companeros bots contra otro equipo de tres.
        /// </summary>
        public const int BotTeamSize = 3;

        /// <summary>Que tan adentro del borde de la cancha se pone cada arco.</summary>
        public const float GoalPullIn = 3.5f;

        /// <summary>Segundos de festejo antes de volver la pelota al medio.</summary>
        public const float ResetDelay = 2.5f;

        /// <summary>Puntos de un gol en el deathmatch. Un poco menos que una baja de jugador.</summary>
        public const int DeathmatchGoalPoints = 3;

        /// <summary>Puntos de un gol en el modo futbol: uno, y dos en el tramo final.</summary>
        public const int FootballGoalPoints = 1;

        /// <summary>Plata de un gol en extraccion. Va a lo que se lleva encima: hay que sacarla.</summary>
        public const int ExtractionGoalCash = 150;
    }
}
