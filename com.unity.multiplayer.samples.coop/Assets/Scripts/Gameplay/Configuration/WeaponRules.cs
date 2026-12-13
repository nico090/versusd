using System.Collections.Generic;
using UnityEngine;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// Un arma de fuego. Viaja como byte en una SyncVar de <c>ServerCharacter</c>.
    /// </summary>
    /// <remarks>
    /// Sincronizado como byte por Mirror y usado para el orden de los prototipos de accion en
    /// <c>GameDataSource</c>: agregar al final es seguro, reordenar no. Los ids de texto son los de
    /// <c>master-server/app/progression.py</c> (<c>WEAPONS</c>).
    /// </remarks>
    public enum Weapon : byte
    {
        None = 0,
        Revolver = 1,
        Escopeta = 2,
        Bengalero = 3,
    }

    /// <summary>
    /// Las armas de fuego: solo existen en la extraccion, tienen municion limitada y pegan menos que
    /// el ataque basico del puesto. La ventaja es el alcance, no el daño
    /// (docs/plans/TIENDA-EXTRACCION.md).
    /// </summary>
    /// <remarks>
    /// Todos los numeros viven aca y no en un .asset: las acciones de las armas se arman en codigo
    /// (ver <c>GameDataSource</c>), asi que no hay asset que Unity pueda dejar viejo en el build.
    /// </remarks>
    public static class WeaponRules
    {
        /// <summary>Lo mas que se puede apuntar para arriba o para abajo (tiros y poderes).</summary>
        public const float MaxPitchDegrees = 70f;

        /// <summary>Desvio de un tiro o poder lanzado en movimiento, en grados para cada lado.</summary>
        public const float MovingSpreadDegrees = 2.5f;

        /// <summary>Cuanto se desvia un tiro: quieto, nada (la mira es exacta); moviendose, un poco.</summary>
        public static float Spread(bool moving) => moving ? MovingSpreadDegrees : 0f;

        /// <summary>
        /// La direccion plana <paramref name="flat"/> con la inclinacion de <paramref name="requested"/>,
        /// acotada a <see cref="MaxPitchDegrees"/>. Sin pedido, la plana.
        /// </summary>
        public static Vector3 WithPitch(Vector3 flat, Vector3 requested)
        {
            if (requested.sqrMagnitude < 1e-4f || flat.sqrMagnitude < 1e-4f) return flat;
            var r = requested.normalized;
            float horizontal = new Vector2(r.x, r.z).magnitude;
            float pitch = Mathf.Atan2(r.y, horizontal) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(pitch, -MaxPitchDegrees, MaxPitchDegrees) * Mathf.Deg2Rad;
            flat.y = 0f;
            return (flat.normalized * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch)).normalized;
        }

        static readonly Dictionary<string, Weapon> s_Ids = new Dictionary<string, Weapon>
        {
            { "revolver", Weapon.Revolver },
            { "escopeta", Weapon.Escopeta },
            { "bengalero", Weapon.Bengalero },
        };

        /// <summary>Todas las armas, sin <see cref="Weapon.None"/>, en el orden de sus prototipos.</summary>
        public static readonly Weapon[] All = { Weapon.Revolver, Weapon.Escopeta, Weapon.Bengalero };

        /// <summary>El ataque basico mas flojo de los cuatro puestos (Picaro: 25 × 0,9).</summary>
        public const int WeakestBasicAttack = 22;

        /// <summary>Solo en la extraccion. En los otros modos las armas no existen.</summary>
        public static bool Allowed(GameMode mode) => mode == GameMode.Extraction;

        public static Weapon FromId(string id) =>
            id != null && s_Ids.TryGetValue(id, out var weapon) ? weapon : Weapon.None;

        public static string DisplayName(Weapon weapon)
        {
            switch (weapon)
            {
                case Weapon.Revolver: return "REVÓLVER";
                case Weapon.Escopeta: return "ESCOPETA";
                case Weapon.Bengalero: return "BENGALERO";
                default: return string.Empty;
            }
        }

        /// <summary>Balas con las que se entra.</summary>
        public static int Ammo(Weapon weapon)
        {
            switch (weapon)
            {
                case Weapon.Revolver: return 12;
                case Weapon.Escopeta: return 6;
                case Weapon.Bengalero: return 3;
                default: return 0;
            }
        }

        /// <summary>Daño de cada impacto: una bala, un perdigon, o el golpe directo de la bengala.</summary>
        public static int Damage(Weapon weapon)
        {
            switch (weapon)
            {
                case Weapon.Revolver: return 16;
                case Weapon.Escopeta: return 7;
                case Weapon.Bengalero: return 14;
                default: return 0;
            }
        }

        /// <summary>Alcance en metros.</summary>
        public static float Range(Weapon weapon)
        {
            switch (weapon)
            {
                case Weapon.Revolver: return 22f;
                case Weapon.Escopeta: return 9f;
                case Weapon.Bengalero: return 16f;
                default: return 0f;
            }
        }

        /// <summary>Segundos entre tiro y tiro.</summary>
        public static float ReuseSeconds(Weapon weapon)
        {
            switch (weapon)
            {
                case Weapon.Revolver: return 0.6f;
                case Weapon.Escopeta: return 1.2f;
                case Weapon.Bengalero: return 2.5f;
                default: return 0f;
            }
        }

        // ── Escopeta ──────────────────────────────────────────────────────────────────────────

        /// <summary>Perdigones por cartucho.</summary>
        public const int Pellets = 5;

        /// <summary>Apertura total del abanico, en grados.</summary>
        public const float SpreadDegrees = 30f;

        /// <summary>
        /// El angulo de cada perdigon respecto de la mira, de izquierda a derecha. Fijo, sin azar:
        /// cliente y servidor dibujan y pegan el mismo abanico sin mandarse nada mas.
        /// </summary>
        public static float PelletAngle(int index) =>
            Pellets <= 1 ? 0f : -SpreadDegrees * 0.5f + SpreadDegrees * index / (Pellets - 1);

        // ── Bengalero ─────────────────────────────────────────────────────────────────────────

        /// <summary>Velocidad de la bengala, en m/s. Lenta: se la ve venir.</summary>
        public const float FlareSpeed = 14f;

        /// <summary>Radio del fuego que deja en el piso.</summary>
        public const float FireRadius = 2.2f;

        /// <summary>Cuanto dura el fuego.</summary>
        public const float FireSeconds = 3.5f;

        /// <summary>Cada cuanto quema el fuego.</summary>
        public const float FireTickSeconds = 0.5f;

        /// <summary>Daño del fuego por tick.</summary>
        public const int FireDamagePerTick = 5;

        /// <summary>Lo que tarda la bengala en llegar a un punto a <paramref name="distance"/> metros.</summary>
        public static float FlareTravelSeconds(float distance) => distance <= 0f ? 0f : distance / FlareSpeed;

        /// <summary>Daño maximo de un disparo si pega todo: todos los perdigones, o bengala mas el fuego entero.</summary>
        public static int MaxDamagePerShot(Weapon weapon)
        {
            switch (weapon)
            {
                case Weapon.Escopeta: return Damage(weapon) * Pellets;
                case Weapon.Bengalero:
                    return Damage(weapon) + FireDamagePerTick * (int)(FireSeconds / FireTickSeconds);
                default: return Damage(weapon);
            }
        }

        /// <summary>Un arma al azar para un bot: la mitad de las veces, ninguna.</summary>
        public static Weapon Random(System.Random random)
        {
            int roll = random.Next(All.Length * 2);
            return roll < All.Length ? All[roll] : Weapon.None;
        }
    }
}
