using System;
using UnityEngine;

namespace VersusD.Gameplay.Configuration
{
    /// <summary>
    /// Cliente: la ropa que este jugador tiene puesta, para vestir los modelos que no son de red
    /// (el Vestuario de CharSelect, los menus). La escribe la UI cuando llega el perfil o cuando se
    /// cambia una prenda; la lee <c>ClientBarraTint</c>. En la arena manda la SyncVar del
    /// personaje, no esto.
    /// </summary>
    /// <remarks>
    /// Vive en Gameplay y no en UI porque la flecha entre assembly va de UI a Gameplay. Se guarda
    /// en PlayerPrefs para que el modelo salga vestido antes de que conteste el master server.
    /// </remarks>
    public static class LocalWardrobe
    {
        const string k_Key = "VersusD.Outfit";

        static Outfit? s_Current;

        /// <summary>Se dispara cuando cambia lo puesto.</summary>
        public static event Action Changed;

        public static Outfit Current
        {
            get
            {
                if (!s_Current.HasValue)
                {
                    int key = PlayerPrefs.GetInt(k_Key, 0);
                    s_Current = new Outfit
                    {
                        Cabeza = Valid((Garment)(key & 0xFF), WardrobeSlot.Cabeza),
                        Torso = Valid((Garment)((key >> 8) & 0xFF), WardrobeSlot.Torso),
                        Piernas = Valid((Garment)((key >> 16) & 0xFF), WardrobeSlot.Piernas),
                        Calzado = Valid((Garment)((key >> 24) & 0xFF), WardrobeSlot.Calzado),
                    };
                }

                return s_Current.Value;
            }
        }

        public static void Set(Outfit outfit)
        {
            if (s_Current.HasValue && s_Current.Value.Equals(outfit)) return;
            s_Current = outfit;
            PlayerPrefs.SetInt(k_Key, outfit.Key);
            Changed?.Invoke();
        }

        /// <summary>Un invitado no tiene ropa: se borra lo que haya quedado de otra cuenta.</summary>
        public static void Clear() => Set(default);

        static Garment Valid(Garment garment, WardrobeSlot slot) =>
            Array.IndexOf(WardrobeRules.All, garment) >= 0 && WardrobeRules.SlotOf(garment) == slot ? garment : Garment.None;
    }
}
