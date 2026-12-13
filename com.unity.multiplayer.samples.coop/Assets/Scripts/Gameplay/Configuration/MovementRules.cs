using UnityEngine;
using VersusD.Gameplay.GameplayObjects.Character;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// Correr y saltar. Correr gasta un aguante que se acaba rapido y depende del puesto; saltar
    /// es un arco corto con un respiro entre salto y salto.
    /// </summary>
    /// <remarks>
    /// <para>En codigo y no en un asset por la misma razon que <see cref="HeroBalance"/>: el
    /// servidor dedicado y el cliente tienen que tener los mismos numeros.</para>
    ///
    /// <para>El aguante es del servidor (ahi se calcula la velocidad). El cliente solo lo dibuja.</para>
    /// </remarks>
    public static class MovementRules
    {
        /// <summary>Cuanto mas rapido se va corriendo.</summary>
        public const float SprintMultiplier = 1.5f;

        /// <summary>Segundos de pausa sin correr antes de que el aguante empiece a volver.</summary>
        public const float RegenDelay = 0.8f;

        /// <summary>Segundos para recuperar el aguante entero, una vez que empezo a volver.</summary>
        public const float RegenSeconds = 3.5f;

        /// <summary>
        /// El que se quedo sin aire no vuelve a correr hasta recuperar esta fraccion: si no,
        /// mantener Shift apretado da tironcitos de un frame cada vez que entra una gota.
        /// </summary>
        public const float RecoverThreshold = 0.35f;

        /// <summary>
        /// Segundos de carrera con el aguante lleno. Se cansan rapido todos; el Gacho, que entra
        /// y sale, es el que mas aguanta, y el Caudillo, el mas pesado, el que menos.
        /// </summary>
        public static float StaminaSeconds(CharacterTypeEnum type)
        {
            switch (type)
            {
                case CharacterTypeEnum.Tank: return 2.0f;
                case CharacterTypeEnum.Archer: return 2.6f;
                case CharacterTypeEnum.Mage: return 2.3f;
                case CharacterTypeEnum.Rogue: return 3.4f;
                default: return 0f;
            }
        }

        // ── Salto ─────────────────────────────────────────────────────────────────────────────

        /// <summary>Lo que dura un salto en el aire.</summary>
        public const float JumpDuration = 0.7f;

        /// <summary>Altura maxima del salto, en metros.</summary>
        public const float JumpHeight = 1.6f;

        /// <summary>Segundos entre un salto y el siguiente (desde que arranca el primero).</summary>
        public const float JumpCooldown = 0.9f;

        /// <summary>
        /// La gravedad del salto, elegida para que la parabola real (la del servidor) llegue a
        /// <see cref="JumpHeight"/> y vuelva al piso en <see cref="JumpDuration"/>.
        /// </summary>
        public const float JumpGravity = 8f * JumpHeight / (JumpDuration * JumpDuration);

        /// <summary>La velocidad hacia arriba con la que arranca un salto.</summary>
        public const float JumpVelocity = 4f * JumpHeight / JumpDuration;

        /// <summary>Un escalon que se sube caminando, sin saltar (el borde de un palet, una vereda).</summary>
        public const float StepHeight = 0.35f;

        /// <summary>
        /// Lo mas alto que se puede subir de un salto: lo que salta el cuerpo mas el escalon que
        /// pasa por encima sin frenar (los choques arrancan un escalon arriba de los pies). No lo
        /// usa el movimiento, que sale solo de la fisica: esta para saber que se puede subir.
        /// </summary>
        public const float MaxClimbHeight = JumpHeight + StepHeight;

        /// <summary>
        /// Una cosa con algun lado mas corto que esto es un objeto (caja, barril, auto) y no piso:
        /// estar arriba de eso es estar fuera de la navegacion, y al caminar fuera del borde se cae.
        /// </summary>
        public const float PropMaxFootprint = 4f;

        /// <summary>
        /// Un paso de la caida: la velocidad vertical baja por la gravedad y la altura sube o baja
        /// con ella. Devuelve cuanto se movio en altura.
        /// </summary>
        public static float FallStep(ref float verticalSpeed, float dt)
        {
            float before = verticalSpeed;
            verticalSpeed -= JumpGravity * dt;
            // Integracion por trapecio: con el paso fijo de la fisica, el pico queda en la altura
            // del salto y no un poco por encima.
            return (before + verticalSpeed) * 0.5f * dt;
        }

        /// <summary>Altura del salto <paramref name="elapsed"/> segundos despues de arrancar: una parabola.</summary>
        public static float JumpHeightAt(float elapsed)
        {
            if (elapsed <= 0f || elapsed >= JumpDuration) return 0f;
            float t = elapsed / JumpDuration;
            return 4f * JumpHeight * t * (1f - t);
        }
    }

    /// <summary>El aguante de un personaje, de 0 (sin aire) a 1 (lleno).</summary>
    public struct Stamina
    {
        public float Value;
        public bool Exhausted;
        public float RestUntil;

        public static Stamina Full => new Stamina { Value = 1f };

        /// <summary>
        /// Avanza el aguante un paso y dice si en este paso se esta corriendo. Se corre si se pide,
        /// si se esta moviendo, si queda aire y si no se esta recuperando de haberlo agotado.
        /// </summary>
        /// <param name="capacitySeconds">Segundos de carrera con el aguante lleno; 0 = no corre.</param>
        public bool Tick(bool wantSprint, bool moving, float deltaTime, float now, float capacitySeconds)
        {
            bool sprinting = wantSprint && moving && !Exhausted && Value > 0f && capacitySeconds > 0f;
            if (sprinting)
            {
                Value -= deltaTime / capacitySeconds;
                RestUntil = now + MovementRules.RegenDelay;
                if (Value <= 0f)
                {
                    Value = 0f;
                    Exhausted = true;
                }

                return true;
            }

            if (now >= RestUntil && Value < 1f)
            {
                Value = Mathf.Min(1f, Value + deltaTime / MovementRules.RegenSeconds);
            }

            if (Exhausted && Value >= MovementRules.RecoverThreshold) Exhausted = false;
            return false;
        }
    }
}
