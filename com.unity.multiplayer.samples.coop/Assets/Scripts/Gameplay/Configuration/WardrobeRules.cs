using System;
using System.Collections.Generic;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>Las cuatro ranuras de ropa, en el orden en que las manda el master server.</summary>
    public enum WardrobeSlot : byte
    {
        Cabeza = 0,
        Torso = 1,
        Piernas = 2,
        Calzado = 3,
    }

    /// <summary>
    /// Una prenda. Viaja como byte en una SyncVar por ranura de <c>ServerCharacter</c>.
    /// </summary>
    /// <remarks>
    /// Sincronizado como byte por Mirror: agregar un valor nuevo al final es seguro, reordenar no.
    /// Los ids de texto son los de <c>master-server/app/progression.py</c> (<c>WARDROBE</c>).
    /// </remarks>
    public enum Garment : byte
    {
        None = 0,
        GorroLana = 1,
        GorraVisera = 2,
        BuzoCanguro = 3,
        CamperaRompeviento = 4,
        Jogging = 5,
        Bermuda = 6,
        Botines = 7,
        Ojotas = 8,
    }

    /// <summary>Lo que lleva puesto un personaje: una prenda por ranura.</summary>
    [Serializable]
    public struct Outfit : IEquatable<Outfit>
    {
        public Garment Cabeza;
        public Garment Torso;
        public Garment Piernas;
        public Garment Calzado;

        public Garment this[WardrobeSlot slot]
        {
            get
            {
                switch (slot)
                {
                    case WardrobeSlot.Cabeza: return Cabeza;
                    case WardrobeSlot.Torso: return Torso;
                    case WardrobeSlot.Piernas: return Piernas;
                    default: return Calzado;
                }
            }
            set
            {
                switch (slot)
                {
                    case WardrobeSlot.Cabeza: Cabeza = value; break;
                    case WardrobeSlot.Torso: Torso = value; break;
                    case WardrobeSlot.Piernas: Piernas = value; break;
                    default: Calzado = value; break;
                }
            }
        }

        public bool IsEmpty => Cabeza == Garment.None && Torso == Garment.None
                               && Piernas == Garment.None && Calzado == Garment.None;

        /// <summary>Las cuatro prendas en un numero, para claves de cache y comparaciones.</summary>
        public int Key => (int)Cabeza | (int)Torso << 8 | (int)Piernas << 16 | (int)Calzado << 24;

        public bool Equals(Outfit other) => Key == other.Key;
        public override bool Equals(object obj) => obj is Outfit other && Equals(other);
        public override int GetHashCode() => Key;
    }

    /// <summary>
    /// Cuanto cambia una estadistica por la ropa puesta. Todo multiplicador: 1 es "no cambia".
    /// </summary>
    public struct WardrobeBonus
    {
        /// <summary>Multiplica la vida maxima.</summary>
        public float MaxHp;

        /// <summary>Multiplica la velocidad al caminar.</summary>
        public float Speed;

        /// <summary>Multiplica los segundos de aguante para correr.</summary>
        public float Stamina;

        /// <summary>Multiplica el daño recibido (menos de 1 es resistencia).</summary>
        public float DamageTaken;

        /// <summary>Multiplica los segundos que hay que aguantar en una salida.</summary>
        public float ExtractTime;

        public static WardrobeBonus None => new WardrobeBonus
        {
            MaxHp = 1f, Speed = 1f, Stamina = 1f, DamageTaken = 1f, ExtractTime = 1f,
        };

        public bool IsNone => MaxHp == 1f && Speed == 1f && Stamina == 1f && DamageTaken == 1f && ExtractTime == 1f;
    }

    /// <summary>
    /// La ropa: a que ranura va cada prenda, cuanto mejora y en que modo cuenta. Es para siempre
    /// (no se pierde al caer) y se ve en todos los modos, pero sus mejoras <b>solo cuentan en la
    /// extraccion</b>. Eso lo decide el servidor dedicado con <see cref="Counts"/>; ni el cliente ni
    /// el master server.
    /// </summary>
    /// <remarks>
    /// Las descripciones que ve el jugador estan en el master server; los numeros viven aca porque
    /// los aplica el servidor dedicado. Si se cambia uno, cambiar el texto de alla tambien.
    /// </remarks>
    public static class WardrobeRules
    {
        public const int SlotCount = 4;

        static readonly Dictionary<string, Garment> s_Ids = new Dictionary<string, Garment>
        {
            { "gorro_lana", Garment.GorroLana },
            { "gorra_visera", Garment.GorraVisera },
            { "buzo_canguro", Garment.BuzoCanguro },
            { "campera_rompeviento", Garment.CamperaRompeviento },
            { "jogging", Garment.Jogging },
            { "bermuda", Garment.Bermuda },
            { "botines", Garment.Botines },
            { "ojotas", Garment.Ojotas },
        };

        /// <summary>Todas las prendas que existen, sin <see cref="Garment.None"/>.</summary>
        public static readonly Garment[] All =
        {
            Garment.GorroLana, Garment.GorraVisera, Garment.BuzoCanguro, Garment.CamperaRompeviento,
            Garment.Jogging, Garment.Bermuda, Garment.Botines, Garment.Ojotas,
        };

        /// <summary>True si la ropa da mejoras en este modo. Solo en la extraccion.</summary>
        public static bool Counts(GameMode mode) => mode == GameMode.Extraction;

        public static WardrobeSlot SlotOf(Garment garment)
        {
            switch (garment)
            {
                case Garment.GorroLana:
                case Garment.GorraVisera:
                    return WardrobeSlot.Cabeza;
                case Garment.BuzoCanguro:
                case Garment.CamperaRompeviento:
                    return WardrobeSlot.Torso;
                case Garment.Jogging:
                case Garment.Bermuda:
                    return WardrobeSlot.Piernas;
                default:
                    return WardrobeSlot.Calzado;
            }
        }

        /// <summary>La prenda de un id del master server; <see cref="Garment.None"/> si no la conoce.</summary>
        public static Garment FromId(string id) =>
            id != null && s_Ids.TryGetValue(id, out var garment) ? garment : Garment.None;

        /// <summary>
        /// Lo puesto, a partir de la lista del master server (una por ranura, en el orden de
        /// <see cref="WardrobeSlot"/>, "" donde no hay nada). Una prenda en la ranura equivocada o
        /// desconocida se descarta: el master ya lo valida, pero el servidor no le cree a ciegas.
        /// </summary>
        public static Outfit FromIds(IList<string> ids)
        {
            var outfit = new Outfit();
            if (ids == null) return outfit;
            for (int i = 0; i < ids.Count && i < SlotCount; i++)
            {
                var garment = FromId(ids[i]);
                if (garment != Garment.None && (int)SlotOf(garment) == i) outfit[(WardrobeSlot)i] = garment;
            }

            return outfit;
        }

        /// <summary>
        /// Lo puesto, sin las prendas que no existen o que estan en otra ranura. Para lo que
        /// reclama un cliente en una partida por relay: no se le cree a ciegas.
        /// </summary>
        public static Outfit Sanitize(Outfit outfit)
        {
            var clean = new Outfit();
            for (int i = 0; i < SlotCount; i++)
            {
                var slot = (WardrobeSlot)i;
                var garment = outfit[slot];
                if (Array.IndexOf(All, garment) >= 0 && SlotOf(garment) == slot) clean[slot] = garment;
            }

            return clean;
        }

        /// <summary>Lo que aporta una prenda sola, sin mirar el modo.</summary>
        public static WardrobeBonus Of(Garment garment)
        {
            var b = WardrobeBonus.None;
            switch (garment)
            {
                case Garment.GorroLana: b.MaxHp = 1.05f; break;
                case Garment.GorraVisera: b.ExtractTime = 0.90f; break;
                case Garment.BuzoCanguro: b.MaxHp = 1.06f; break;
                case Garment.CamperaRompeviento: b.DamageTaken = 0.94f; break;
                case Garment.Jogging: b.Stamina = 1.15f; break;
                case Garment.Bermuda: b.Speed = 1.03f; break;
                case Garment.Botines: b.Speed = 1.04f; break;
                case Garment.Ojotas: b.Stamina = 1.20f; break;
            }

            return b;
        }

        /// <summary>La suma de lo puesto, si la ropa cuenta; si no, <see cref="WardrobeBonus.None"/>.</summary>
        public static WardrobeBonus BonusFor(Outfit outfit, bool counts)
        {
            var total = WardrobeBonus.None;
            if (!counts) return total;
            for (int i = 0; i < SlotCount; i++)
            {
                var b = Of(outfit[(WardrobeSlot)i]);
                total.MaxHp *= b.MaxHp;
                total.Speed *= b.Speed;
                total.Stamina *= b.Stamina;
                total.DamageTaken *= b.DamageTaken;
                total.ExtractTime *= b.ExtractTime;
            }

            return total;
        }

        /// <summary>La suma de lo puesto en un modo: cero fuera de la extraccion.</summary>
        public static WardrobeBonus BonusFor(Outfit outfit, GameMode mode) => BonusFor(outfit, Counts(mode));

        /// <summary>
        /// Ropa al azar para un bot: cada ranura con una prenda de esa ranura o nada. Recibe el
        /// numero al azar de afuera para que el test pueda fijarlo.
        /// </summary>
        public static Outfit Random(System.Random random)
        {
            var outfit = new Outfit();
            foreach (var garment in All)
            {
                var slot = SlotOf(garment);
                // Una de cada tres veces se queda con la que ya tenia (o con nada): no todos los
                // bots van vestidos de pies a cabeza.
                if (random.Next(3) != 0 && (outfit[slot] == Garment.None || random.Next(2) == 0)) outfit[slot] = garment;
            }

            return outfit;
        }
    }
}
