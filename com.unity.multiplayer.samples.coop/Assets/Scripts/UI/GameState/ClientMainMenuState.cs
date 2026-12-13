using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.UI;
using VersusD.MasterServer;
using VersusD.Utils;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using VContainer.Unity;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Main menu state. Shows LoginUI first; main menu buttons are gated until authenticated.
    /// </summary>
    public class ClientMainMenuState : GameStateBehaviour
    {
        public override GameState ActiveState => GameState.MainMenu;

        [SerializeField] NameGenerationData m_NameGenerationData;
        [SerializeField] SessionUIMediator m_SessionUIMediator;
        [SerializeField] IPUIMediator m_IPUIMediator;
        [SerializeField] Button m_SessionButton;
        [SerializeField] GameObject m_SignInSpinner;
        [SerializeField] UIProfileSelector m_UIProfileSelector;
        [SerializeField] UITooltipDetector m_UGSSetupTooltipDetector;
        [SerializeField] LoginUI m_LoginUI;
        [SerializeField] Text m_UsernameLabel;

        [Inject] ProfileManager m_ProfileManager;
        [Inject] MasterServerFacade m_MasterServerFacade;

        public IObjectResolver Container { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            Unlocked = false;
            m_SessionUIMediator?.Hide();
            m_IPUIMediator?.Hide();
            if (m_SessionButton) m_SessionButton.interactable = false;
            if (m_SignInSpinner) m_SignInSpinner.SetActive(false);
            if (m_UGSSetupTooltipDetector) m_UGSSetupTooltipDetector.enabled = false;
            if (m_UsernameLabel) m_UsernameLabel.text = string.Empty;
        }

        void Start()
        {
            if (m_LoginUI != null)
            {
                m_LoginUI.OnAuthSuccess += OnAuthSuccess;

                // Volver de una partida (Return to menu, PostGame) recarga esta escena, pero la
                // sesion sigue: el facade es singleton y conserva el token. Pedir el login de nuevo
                // obligaba a reloguearse despues de cada partida.
                if (m_MasterServerFacade != null && m_MasterServerFacade.IsAuthenticated)
                {
                    m_LoginUI.Hide();
                    UnlockMainMenu(m_MasterServerFacade.Username);
                    return;
                }

                m_LoginUI.Show();
            }
            else
            {
                // No LoginUI in scene — skip auth gate (editor / direct-IP-only builds)
                UnlockMainMenu(string.Empty);
            }
        }

        void OnDestroy()
        {
            if (m_LoginUI != null)
                m_LoginUI.OnAuthSuccess -= OnAuthSuccess;
        }

        protected override void Configure(IContainerBuilder builder)
        {
            base.Configure(builder);
            builder.RegisterComponent(m_NameGenerationData);
            builder.RegisterComponent(m_SessionUIMediator);
            builder.RegisterComponent(m_IPUIMediator);
            if (m_LoginUI != null)
                builder.RegisterComponent(m_LoginUI);
        }

        void OnAuthSuccess(string username)
        {
            m_LoginUI?.Hide();
            UnlockMainMenu(username);
        }

        void UnlockMainMenu(string username)
        {
            if (m_UsernameLabel) m_UsernameLabel.text = username;
            if (m_SessionButton) m_SessionButton.interactable = true;

            Unlocked = true;

            // Transmision: ya no se salta directo a la lista de salas. Se queda en el Inicio
            // (InicioScreen), que abre la lista con JUGAR. Lo de abajo es de antes:
            // Straight into the lobby. Signing in was the only thing gating it, and "Start
            // Session" was the one button on this screen anybody was ever going to press — a menu
            // whose every path leads to the same panel is a click, not a choice.
            //
            // The button stays (behind the panel) instead of being removed: the lobby's own
            // Cancel drops the player back here, and without it there would be no way back in.
        }

        /// <summary>Verdadero cuando ya se entro (login o IP directa): el Inicio se puede mostrar.</summary>
        public static bool Unlocked { get; private set; }

        public void OnStartClicked()
        {
            // "Start Session" opens the master-server lobby UI: create a room
            // (P2P or dedicated/VPS via the injected toggle) or browse & join
            // public rooms. This is the path that can spawn a dedicated container.
            m_IPUIMediator?.Hide();
            m_SessionUIMediator?.Show();
        }

        public void OnDirectIPClicked()
        {
            // "Start with IP" is the direct peer-to-peer path (host/join by IP),
            // bypassing the master server entirely.
            m_SessionUIMediator?.Hide();
            m_IPUIMediator?.Show();
        }

        public void OnChangeProfileClicked()
        {
            m_UIProfileSelector?.Show();
        }
    }
}
