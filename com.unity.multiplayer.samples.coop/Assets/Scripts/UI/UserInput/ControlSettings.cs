using System;
using UnityEngine;

namespace VersusD.Gameplay.UserInput
{
    /// <summary>
    /// Como se juega: la camara (al hombro, tipo shooter en tercera persona, o la clasica de
    /// arriba), la sensibilidad, el eje vertical, el hombro y si correr se mantiene o se alterna.
    /// Se guarda en el equipo del jugador.
    /// </summary>
    public static class ControlSettings
    {
        public enum CameraMode { Hombro = 0, Clasica = 1 }

        const string k_Prefix = "VersusD.Controles.";

        /// <summary>Se dispara cuando cambia cualquier ajuste.</summary>
        public static event Action Changed;

        /// <summary>
        /// Por ahora la unica camara es la del hombro. La clasica sigue en el codigo (la orbital
        /// de Cinemachine, que ShoulderCamera apaga) por si se vuelve a ofrecer, pero no se elige.
        /// </summary>
        public static CameraMode Camera => CameraMode.Hombro;

        /// <summary>Multiplicador de la velocidad de giro, de 0,2 a 3.</summary>
        public static float Sensitivity
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(k_Prefix + "Sensibilidad", 1f), MinSensitivity, MaxSensitivity);
            set
            {
                PlayerPrefs.SetFloat(k_Prefix + "Sensibilidad", Mathf.Clamp(value, MinSensitivity, MaxSensitivity));
                Changed?.Invoke();
            }
        }

        public const float MinSensitivity = 0.2f;
        public const float MaxSensitivity = 3f;

        /// <summary>Mover el mouse para arriba mira para abajo.</summary>
        public static bool InvertY
        {
            get => PlayerPrefs.GetInt(k_Prefix + "InvertirY", 0) == 1;
            set => Set("InvertirY", value ? 1 : 0);
        }

        /// <summary>La camara va sobre el hombro izquierdo en vez del derecho.</summary>
        public static bool LeftShoulder
        {
            get => PlayerPrefs.GetInt(k_Prefix + "HombroIzquierdo", 0) == 1;
            set => Set("HombroIzquierdo", value ? 1 : 0);
        }

        /// <summary>Shift alterna correr (un toque prende, otro apaga) en vez de mantenerlo.</summary>
        public static bool ToggleSprint
        {
            get => PlayerPrefs.GetInt(k_Prefix + "AlternarCorrer", 0) == 1;
            set => Set("AlternarCorrer", value ? 1 : 0);
        }

        /// <summary>
        /// Poderes como inventario, tipo Fortnite: 1, 2, 3 y Q (o la rueda) eligen que va en la
        /// mano, y el click izquierdo usa eso. Apagado, cada tecla dispara su poder al toque y el
        /// click derecho es el poder de la clase, como antes. Prendido por defecto.
        /// </summary>
        public static bool PowerInventory
        {
            get => PlayerPrefs.GetInt(k_Prefix + "InventarioPoderes", 1) == 1;
            set => Set("InventarioPoderes", value ? 1 : 0);
        }

        static void Set(string key, int value)
        {
            PlayerPrefs.SetInt(k_Prefix + key, value);
            Changed?.Invoke();
        }
    }
}
