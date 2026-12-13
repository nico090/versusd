using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VersusD.Gameplay.UI;
using VersusD.Gameplay.UI.Style;

namespace VersusD.Gameplay.UserInput
{
    /// <summary>
    /// Ajustes ▸ Controles: la sensibilidad de la camara, el eje vertical, el hombro y como se
    /// corre. Se abre desde el menu de pausa; se arma por codigo con el kit.
    /// </summary>
    public class ControlsSettingsUI : MonoBehaviour
    {
        static ControlsSettingsUI s_Instance;

        /// <summary>True si la ventana de controles esta abierta (la camara suelta el cursor).</summary>
        public static bool IsOpen => s_Instance != null && s_Instance.isActiveAndEnabled;

        TextMeshProUGUI m_SensitivityText;

        /// <summary>Abre la ventana, creandola la primera vez.</summary>
        public static void Open()
        {
            if (s_Instance == null)
            {
                var go = new GameObject(nameof(ControlsSettingsUI));
                DontDestroyOnLoad(go);
                s_Instance = go.AddComponent<ControlsSettingsUI>();
                s_Instance.Build();
            }

            s_Instance.gameObject.SetActive(true);
            s_Instance.RefreshAll();
        }

        void Close() => gameObject.SetActive(false);

        void Build()
        {
            // Por encima del menu de pausa (que dibuja en 200-300).
            UIKit.Root(gameObject, "Controles", 330);
            var screen = UIKit.Screen(transform, "Pantalla");
            UIKit.Scrim(screen).GetComponent<Button>().onClick.AddListener(Close);

            var card = UIKit.Card(screen, "Card", new Vector2(640f, 0f), UIKit.Unit * 4f, UIKit.Unit * 1.5f);
            UIKit.Text(card, "Controles", UIKit.TextStyle.Title);
            UIKit.Divider(card);

            UIKit.Text(card, "SENSIBILIDAD", UIKit.TextStyle.Label, TextAlignmentOptions.Left);
            var sensitivity = UIKit.Row(card, "Sensibilidad", UIKit.Unit * 1.5f, 0f, TextAnchor.MiddleCenter);
            UIKit.Flexible(sensitivity, UIKit.ControlHeight, expandWidth: true);
            UIKit.Button(sensitivity, "−", UIKit.Role.Secondary, () => StepSensitivity(-0.1f), width: 80f);
            m_SensitivityText = UIKit.Text(sensitivity, "", UIKit.TextStyle.Heading);
            UIKit.Flexible(m_SensitivityText.rectTransform, UIKit.ControlHeight, 160f);
            UIKit.Button(sensitivity, "+", UIKit.Role.Secondary, () => StepSensitivity(0.1f), width: 80f);

            Checkbox(card, "Invertir el eje vertical", ControlSettings.InvertY, v => ControlSettings.InvertY = v);
            Checkbox(card, "Cámara sobre el hombro izquierdo", ControlSettings.LeftShoulder,
                v => ControlSettings.LeftShoulder = v);
            Checkbox(card, "Shift alterna correr (en vez de mantenerlo)", ControlSettings.ToggleSprint,
                v => ControlSettings.ToggleSprint = v);
            Checkbox(card, "Poderes como inventario (1-2-3-Q o la rueda eligen, el click usa)",
                ControlSettings.PowerInventory, v => ControlSettings.PowerInventory = v);

            UIKit.Divider(card);
            UIKit.Text(card,
                "WASD mover · Shift correr · Espacio saltar · Click izq. usar lo que tenés en la mano · " +
                "Click der. golpe rápido · 1-2-3-Q o rueda cambiar de poder · Tab mapa · Alt soltar el mouse",
                UIKit.TextStyle.Caption);
            UIKit.Button(card, "Listo", UIKit.Role.Primary, Close, UIIcons.Icon.Check);
        }

        static void Checkbox(Transform parent, string label, bool value, System.Action<bool> set)
        {
            var toggle = UIKit.Checkbox(parent, label, value);
            toggle.onValueChanged.AddListener(v => set(v));
        }

        void StepSensitivity(float delta)
        {
            ControlSettings.Sensitivity = Mathf.Round((ControlSettings.Sensitivity + delta) * 10f) / 10f;
            RefreshAll();
        }

        void RefreshAll()
        {
            m_SensitivityText.text = ControlSettings.Sensitivity.ToString("0.0") + "×";
        }
    }
}
