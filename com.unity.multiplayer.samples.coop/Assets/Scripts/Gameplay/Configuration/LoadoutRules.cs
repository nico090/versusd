using System;
using System.Collections.Generic;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// El equipo con el que se entra a una incursion de extraccion, como flags: entra en una
    /// SyncVar de un byte y el cliente puede mostrarlo sin preguntarle a nadie.
    /// </summary>
    /// <remarks>
    /// Sincronizado como byte por Mirror: agregar un valor nuevo al final es seguro, reordenar no.
    /// </remarks>
    [Flags]
    public enum LoadoutItems : byte
    {
        None = 0,
        Botiquin = 1 << 0,
        Zapatillas = 1 << 1,
        Manopla = 1 << 2,
        Seguro = 1 << 3,
    }

    /// <summary>
    /// Lo que hace cada objeto del bolso dentro de la incursion. Los ids son los del master server
    /// (<c>app/progression.py</c>, <c>CATALOG</c>); los numeros viven aca porque los aplica el
    /// servidor dedicado y los muestra el cliente, y los dos tienen que estar de acuerdo.
    /// </summary>
    public static class LoadoutRules
    {
        /// <summary>Botiquin: multiplica la vida maxima.</summary>
        public const float BotiquinMaxHp = 1.25f;

        /// <summary>Zapatillas nuevas: multiplica la velocidad.</summary>
        public const float ZapatillasSpeed = 1.12f;

        /// <summary>Manopla: multiplica el daño que se hace.</summary>
        public const float ManoplaDamage = 1.15f;

        static readonly Dictionary<string, LoadoutItems> s_Ids = new Dictionary<string, LoadoutItems>
        {
            { "botiquin", LoadoutItems.Botiquin },
            { "zapatillas", LoadoutItems.Zapatillas },
            { "manopla", LoadoutItems.Manopla },
            { "seguro", LoadoutItems.Seguro },
        };

        /// <summary>Los flags de una lista de ids del master server. Los ids que no conoce se ignoran.</summary>
        public static LoadoutItems FromIds(IEnumerable<string> ids)
        {
            var items = LoadoutItems.None;
            if (ids == null) return items;
            foreach (var id in ids)
            {
                if (id != null && s_Ids.TryGetValue(id, out var flag)) items |= flag;
            }

            return items;
        }

        /// <summary>La vida maxima con el equipo puesto.</summary>
        public static int MaxHitPoints(int baseMax, LoadoutItems items) =>
            (items & LoadoutItems.Botiquin) != 0 ? (int)Math.Round(baseMax * BotiquinMaxHp) : baseMax;

        public static float SpeedMultiplier(LoadoutItems items) =>
            (items & LoadoutItems.Zapatillas) != 0 ? ZapatillasSpeed : 1f;

        public static float DamageMultiplier(LoadoutItems items) =>
            (items & LoadoutItems.Manopla) != 0 ? ManoplaDamage : 1f;
    }
}
