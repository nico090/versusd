using TMPro;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameState;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// El selector de modo: en el menu principal elige el modo preferido (se guarda en esta
    /// maquina); en CharSelect muestra el modo de la proxima partida y, al lider de la sala, un
    /// boton para cambiarlo.
    /// </summary>
    /// <remarks>
    /// <para>El preferido del menu se aplica solo cuando el lider entra a la sala: una vez por
    /// sala, asi si despues lo cambia ahi adentro, no se lo pisa.</para>
    ///
    /// <para>Armado en codigo y no en el prefab de CharSelect: un cambio de prefab con el Editor
    /// abierto puede no llegar al build, y este proyecto ya resolvio asi toda su UI en runtime.</para>
    ///
    /// <para>El servidor es el que decide: <see cref="NetworkCharSelection.CmdSetMode"/> ignora a
    /// quien no sea el lider. El boton solo se esconde para no ofrecer algo que no va a andar. El
    /// lider se reconoce por PlayerId, porque un cliente remoto no conoce su connectionId.</para>
    /// </remarks>
    public class ModeSelectorUI : MonoBehaviour
    {
        /// <summary>Por encima de la pantalla de CharSelect, por debajo de los overlays.</summary>
        const int k_SortingOrder = 150;

        /// <summary>Cada cuanto se busca el NetworkCharSelection fuera de CharSelect.</summary>
        const float k_LookupSeconds = 0.5f;

        static ModeSelectorUI s_Instance;

        CanvasGroup m_Group;
        RectTransform m_Card;
        TextMeshProUGUI m_ModeName;
        TextMeshProUGUI m_Pitch;
        TextMeshProUGUI m_Hint;
        Button m_Switch;
        TextMeshProUGUI m_SwitchLabel;

        NetworkCharSelection m_Selection;
        float m_NextLookup;
        GameMode m_Shown = (GameMode)255;
        bool m_ShownLeader;
        bool m_ShownMenu;

        /// <summary>La sala (netId) donde ya se aplico el modo preferido.</summary>
        uint m_PreferenceAppliedTo;

        const string k_PreferredModeKey = "VersusD.PreferredMode";

        /// <summary>En el menu principal la esquina de arriba a la izquierda esta libre.</summary>
        static readonly Vector2 k_MenuPosition = new Vector2(24f, -24f);

        /// <summary>
        /// En la sala, arriba a la izquierda esta la caja con el nombre de la sala (hasta -326) y
        /// abajo de ella el boton del tutorial (de -348 a -436, ver TutorialReplayButton). La card
        /// va debajo de los dos; abajo de todo queda ClubSelectorUI.
        /// </summary>
        static readonly Vector2 k_RoomPosition = new Vector2(24f, -452f);

        /// <summary>
        /// Verdadero mientras una pantalla propia (Inicio, Vestuario) muestra el modo a su manera:
        /// la tarjeta no se ve, pero la preferencia se sigue aplicando al entrar a una sala.
        /// </summary>
        public static bool Hidden;

        public static GameMode PreferredMode
        {
            get
            {
                int stored = PlayerPrefs.GetInt(k_PreferredModeKey, (int)GameMode.Deathmatch);
                return System.Enum.IsDefined(typeof(GameMode), (byte)stored) ? (GameMode)stored : GameMode.Deathmatch;
            }
            set
            {
                PlayerPrefs.SetInt(k_PreferredModeKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static void Install()
        {
            if (s_Instance != null)
            {
                return;
            }

            var host = new GameObject(nameof(ModeSelectorUI));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<ModeSelectorUI>();
        }

        void Awake()
        {
            UIKit.Root(gameObject, nameof(ModeSelectorUI), k_SortingOrder);

            var card = UIKit.Card(transform, "ModeCard", new Vector2(440f, 0f), UIKit.Unit * 2f, UIKit.Unit);
            // Columna izquierda: el centro es de los asientos y la esquina derecha del menu.
            // La altura depende de la escena (ver k_RoomPosition).
            card.anchorMin = new Vector2(0f, 1f);
            card.anchorMax = new Vector2(0f, 1f);
            card.pivot = new Vector2(0f, 1f);
            card.anchoredPosition = k_MenuPosition;
            m_Card = card;

            UIKit.Text(card, "MODO DE JUEGO", UIKit.TextStyle.Caption, TextAlignmentOptions.Left);
            m_ModeName = UIKit.Text(card, string.Empty, UIKit.TextStyle.Heading, TextAlignmentOptions.Left);
            m_Pitch = UIKit.Text(card, string.Empty, UIKit.TextStyle.Caption, TextAlignmentOptions.Left, HudSkin.TextPrimary);

            m_Switch = UIKit.Button(card, "CAMBIAR", UIKit.Role.Secondary, OnSwitchClicked, UIIcons.Icon.Refresh);
            m_SwitchLabel = m_Switch.GetComponentInChildren<TextMeshProUGUI>();

            m_Hint = UIKit.Text(card, "El modo lo elige el que abrió la sala.", UIKit.TextStyle.Caption,
                TextAlignmentOptions.Left);

            m_Group = card.gameObject.AddComponent<CanvasGroup>();
            m_Group.alpha = 0f;
            m_Group.blocksRaycasts = false;
            m_Group.interactable = false;
        }

        void Update()
        {
            if (m_Selection == null && Time.unscaledTime >= m_NextLookup)
            {
                m_NextLookup = Time.unscaledTime + k_LookupSeconds;
                m_Selection = FindAnyObjectByType<NetworkCharSelection>();
            }

            bool inRoom = m_Selection != null && m_Selection.netId != 0 && !m_Selection.IsSessionClosed;
            bool inMenu = !inRoom && SceneManager.GetActiveScene().name == "MainMenu";
            SetVisible((inRoom || inMenu) && !Hidden);
            if (!inRoom && !inMenu)
            {
                return;
            }

            bool leader = inMenu || IsLocalLeader();

            if (inRoom && leader && m_PreferenceAppliedTo != m_Selection.netId)
            {
                m_PreferenceAppliedTo = m_Selection.netId;
                if (m_Selection.Mode != PreferredMode)
                {
                    m_Selection.CmdSetMode(PreferredMode);
                }
            }

            var mode = inMenu ? PreferredMode : m_Selection.Mode;
            if (mode == m_Shown && leader == m_ShownLeader && inMenu == m_ShownMenu)
            {
                return;
            }

            m_Shown = mode;
            m_ShownLeader = leader;
            m_ShownMenu = inMenu;

            m_Card.anchoredPosition = inMenu ? k_MenuPosition : k_RoomPosition;

            m_ModeName.text = MatchSettings.DisplayName(mode);
            m_ModeName.color = mode == GameMode.Extraction ? HudSkin.Gold
                : mode == GameMode.Football ? UIKit.Positive : HudSkin.AccentBlue;
            m_Pitch.text = MatchSettings.Pitch(mode);

            m_Switch.gameObject.SetActive(leader);
            m_Hint.gameObject.SetActive(!leader);
            if (m_SwitchLabel != null)
            {
                m_SwitchLabel.text = "CAMBIAR A " + MatchSettings.DisplayName(Other(mode));
            }
        }

        bool IsLocalLeader()
        {
            string local = ClientAuthPayload.Current?.PlayerId;
            return !string.IsNullOrEmpty(local) && local == m_Selection.LeaderPlayerId;
        }

        static GameMode Other(GameMode mode) => MatchSettings.Next(mode);

        void OnSwitchClicked()
        {
            bool inRoom = m_Selection != null && m_Selection.netId != 0 && !m_Selection.IsSessionClosed;
            if (!inRoom)
            {
                // En el menu: solo cambia la preferencia, que se aplica al abrir la sala.
                PreferredMode = Other(PreferredMode);
                return;
            }

            var next = Other(m_Selection.Mode);
            PreferredMode = next;
            m_Selection.CmdSetMode(next);
        }

        void SetVisible(bool visible)
        {
            m_Group.alpha = visible ? 1f : 0f;
            m_Group.blocksRaycasts = visible;
            m_Group.interactable = visible;
            if (!visible)
            {
                m_Shown = (GameMode)255;
            }
        }

        void OnDestroy()
        {
            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }
    }
}
