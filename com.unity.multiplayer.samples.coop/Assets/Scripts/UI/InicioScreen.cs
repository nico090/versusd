using System.Collections.Generic;
using TMPro;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameState;
using VersusD.Gameplay.UI.Style;
using VersusD.MasterServer;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// El Inicio de la transmision (direccion A, el mockup elegido): el logo arriba a la
    /// izquierda, el menu debajo (JUGAR, MI BOLSO, COMO SE JUEGA, AJUSTES, SALIR), los tres modos
    /// a la derecha, la ficha del jugador arriba a la derecha y el zocalo EN VIVO abajo.
    /// </summary>
    /// <remarks>
    /// <para>Tapa entera la pantalla del sample, que queda detras sin tocar: JUGAR abre la misma
    /// lista de salas de siempre (<see cref="ClientMainMenuState.OnStartClicked"/>) y mientras esa
    /// lista esta a la vista el Inicio se esconde y deja un boton VOLVER, que la lista no tenia.</para>
    ///
    /// <para>El modo que se marca aca es la preferencia de esta maquina
    /// (<see cref="ModeSelectorUI.PreferredMode"/>): se aplica sola al abrir una sala.</para>
    /// </remarks>
    public class InicioScreen : MonoBehaviour
    {
        const string k_Scene = "MainMenu";
        const int k_SortingOrder = 120;

        static InicioScreen s_Instance;

        RectTransform m_Root;
        GameObject m_Main;
        GameObject m_Back;
        readonly List<(GameMode mode, GameObject frame, TextMeshProUGUI chosen)> m_Modes =
            new List<(GameMode, GameObject, TextMeshProUGUI)>();

        TextMeshProUGUI m_ChipName;
        TextMeshProUGUI m_ChipRank;
        TextMeshProUGUI m_ChipCash;
        TextMeshProUGUI m_ChipInitial;
        GameObject m_Chip;
        GameObject m_BolsoButton;
        bool m_ProfileAsked;
        GameMode m_ShownMode = (GameMode)255;

        public static void Install()
        {
            if (s_Instance != null) return;
            var host = new GameObject(nameof(InicioScreen));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<InicioScreen>();
        }

        static MasterServerFacade Facade => FindAnyObjectByType<ConnectionManager>()?.MasterServerFacade;

        void Update()
        {
            bool inMenu = SceneManager.GetActiveScene().name == k_Scene;
            ModeSelectorUI.Hidden = inMenu || VestuarioScreen.Active;
            ClubSelectorUI.Hidden = inMenu || VestuarioScreen.Active;
            BolsoUI.HideOpenButton = inMenu;
            if (m_BolsoButton != null && m_BolsoButton.activeSelf != BolsoUI.Available) m_BolsoButton.SetActive(BolsoUI.Available);

            if (!inMenu)
            {
                if (m_Root != null) m_Root.gameObject.SetActive(false);
                m_ProfileAsked = false;
                return;
            }

            if (m_Root == null) Build();
            m_Root.gameObject.SetActive(true);

            // El Inicio se ve cuando ya se entro y la lista de salas no esta abierta.
            var lobby = FindAnyObjectByType<SessionUIMediator>();
            var ip = FindAnyObjectByType<IPUIMediator>();
            bool lobbyOpen = (lobby != null && lobby.IsShown) || (ip != null && ip.IsShown);
            bool show = ClientMainMenuState.Unlocked && !lobbyOpen;
            if (m_Main.activeSelf != show) m_Main.SetActive(show);
            if (m_Back.activeSelf != lobbyOpen) m_Back.SetActive(lobbyOpen);

            if (show)
            {
                RefreshModes();
                RefreshProfile();
            }
        }

        // ── Armado ────────────────────────────────────────────────────────────────────────────

        void Build()
        {
            m_Root = TvGraphics.Screen(gameObject, "Inicio", k_SortingOrder, out _);
            UIKit.Mark(m_Root.gameObject);

            m_Main = TvGraphics.New(m_Root, "Pantalla").gameObject;
            UIKit.Stretch((RectTransform)m_Main.transform);
            TvGraphics.Backdrop(m_Main.transform);
            var area = SafeAreaFitter.Create(m_Main.transform);

            BuildLogo(area);
            BuildMenu(area);
            BuildModes(area);
            BuildChip(area);

            TvTicker.Build((RectTransform)m_Main.transform, 72f,
                "Consejo: en el galpón del Capo está el mejor botín, y todos lo saben   <color=#F2B705>·</color>   " +
                "Si caés en extracción perdés lo que llevabas encima   <color=#F2B705>·</color>   " +
                "Cuando cae la cana se cierran las salidas: no te quedes con la última   <color=#F2B705>·</color>   " +
                "El Caudillo banca la parada y el Gacho entra y sale sin que lo vean   <color=#F2B705>·</color>   " +
                "En el kiosco del bolso: el botiquín da aguante y la manopla pega más fuerte   <color=#F2B705>·</color>   " +
                Relato.ZocaloCompleto("   <color=#F2B705>·</color>   "));

            // VOLVER, encima de la lista de salas (que se dibuja en 100).
            var back = TvGraphics.Button(m_Root, "Volver", "VOLVER", UIGlyphs.ArrowBack, UIColors.Panel, 72f, 26f,
                CloseLobby, skew: true, display: true, width: 240f);
            var backRect = (RectTransform)back.transform;
            TvGraphics.Pin(backRect, new Vector2(0f, 0f), new Vector2(36f, 36f));
            backRect.sizeDelta = new Vector2(240f, 72f);
            m_Back = back.gameObject;
            m_Back.SetActive(false);
        }

        static void BuildLogo(RectTransform area)
        {
            var logo = TvGraphics.Column(area, "Logo", 6f, TextAnchor.UpperLeft);
            TvGraphics.Pin(logo, new Vector2(0f, 1f), new Vector2(108f, -120f));

            var word = TvGraphics.Row(logo, "Marca", 18f, TextAnchor.LowerLeft, fit: false);
            TvGraphics.Label(word, "Versus", BrandMark.NameStem, 168f, UIColors.Crema, display: true);
            var d = TvGraphics.Plate(word, "D", UIColors.Oro, skew: true, new Vector2(12f, 0f));
            TvGraphics.Label(d.transform, "Letra", BrandMark.NameAccent, 168f, UIColors.Tinta, display: true);

            var tagline = TvGraphics.Label(logo, "Lema", BrandMark.Tagline, 30f, UIColors.Celeste, display: false,
                TextAlignmentOptions.Left);
            tagline.characterSpacing = 6f;
        }

        void BuildMenu(RectTransform area)
        {
            var menu = TvGraphics.Column(area, "Menu", 18f, TextAnchor.UpperLeft);
            TvGraphics.Pin(menu, new Vector2(0f, 1f), new Vector2(108f, -470f));
            const float width = 600f;

            TvGraphics.Button(menu, "Jugar", "JUGAR", UIGlyphs.PlayerPlay, UIColors.Oro, 104f, 52f, Play,
                display: true, width: width);
            m_BolsoButton = TvGraphics.Button(menu, "Bolso", "MI BOLSO", UIGlyphs.Backpack, UIColors.AzulBoca, 76f, 30f,
                BolsoUI.OpenWindow, display: false, width: width).gameObject;
            TvGraphics.Button(menu, "Ajustes", "AJUSTES", UIGlyphs.Settings, UIColors.Panel, 76f, 30f, OpenSettings,
                display: false, width: width);
            var quit = TvGraphics.Button(menu, "Salir", "SALIR", UIGlyphs.Logout, new Color(0f, 0f, 0f, 0f), 64f, 27f,
                Quit, skew: false, display: false, width: width);
            foreach (var t in quit.GetComponentsInChildren<TextMeshProUGUI>()) t.color = UIColors.RojoFilete;
        }

        void BuildModes(RectTransform area)
        {
            var column = TvGraphics.Column(area, "Modos", 21f, TextAnchor.UpperRight);
            TvGraphics.Pin(column, new Vector2(1f, 1f), new Vector2(-84f, -375f));
            const float width = 930f;

            var head = TvGraphics.Row(column, "Titulo", 18f, TextAnchor.MiddleLeft, fit: false);
            TvGraphics.Size(head, width);
            var tag = TvGraphics.Plate(head, "Rotulo", UIColors.RojoFilete, skew: false, new Vector2(15f, 4f));
            TvGraphics.Label(tag.transform, "Texto", "MODO", 21f, UIColors.Crema, display: false).characterSpacing = 4f;
            TvGraphics.Label(head, "Pregunta", "ELEGÍ QUÉ SE JUEGA", 45f, UIColors.Crema, display: true, TextAlignmentOptions.Left);

            ModeCard(column, GameMode.Extraction, UIGlyphs.Backpack, UIColors.Oro, width);
            ModeCard(column, GameMode.Deathmatch, UIGlyphs.Users, UIColors.AzulBoca, width);
            ModeCard(column, GameMode.Football, UIGlyphs.BallFootball, UIColors.VerdeCancha, width);
        }

        void ModeCard(RectTransform parent, GameMode mode, string glyph, Color accent, float width)
        {
            var card = TvGraphics.New(parent, "Modo " + mode);
            var image = card.gameObject.AddComponent<Image>();
            image.color = UIColors.Panel;
            var button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.2f, 1f);
            button.colors = colors;
            button.onClick.AddListener(() => ModeSelectorUI.PreferredMode = mode);

            var layout = card.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(33, 33, 27, 27);
            layout.spacing = 27f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            TvGraphics.Size(card, width);

            var badge = TvGraphics.Plate(card, "Icono", accent, skew: true, new Vector2(10f, 6f));
            TvGraphics.Size(badge, 96f, 96f);
            TvGraphics.Label(badge.transform, "Glifo", glyph, 50f, TvGraphics.InkFor(accent), display: false).font = UIFonts.Icons;

            var text = TvGraphics.Column(card, "Texto", 4f, TextAnchor.MiddleLeft, fit: false);
            TvGraphics.Size(text, flexibleWidth: 1f);
            TvGraphics.Label(text, "Nombre", MatchSettings.DisplayName(mode), 42f, UIColors.Crema, display: true, TextAlignmentOptions.Left);
            var pitch = TvGraphics.Label(text, "Pitch", MatchSettings.Pitch(mode), 23f,
                new Color(UIColors.Crema.r, UIColors.Crema.g, UIColors.Crema.b, 0.8f), display: false, TextAlignmentOptions.Left);
            pitch.font = UIFonts.Body;
            pitch.enableWordWrapping = true;
            TvGraphics.Size(pitch, 620f);

            var chosen = TvGraphics.Label(card, "Elegido", "ELEGIDO", 21f, UIColors.Oro, display: false);
            chosen.characterSpacing = 4f;
            var frame = TvGraphics.Frame(card, UIColors.Oro, 5f);
            m_Modes.Add((mode, frame, chosen));
        }

        void BuildChip(RectTransform area)
        {
            var chip = TvGraphics.Plate(area, "Ficha", UIColors.Panel, skew: false, new Vector2(18f, 14f), 20f);
            var rect = (RectTransform)chip.transform;
            TvGraphics.Pin(rect, new Vector2(1f, 1f), new Vector2(-48f, -42f));
            var fitter = chip.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            m_Chip = chip.gameObject;

            var avatar = TvGraphics.Plate(chip.transform, "Avatar", UIColors.AzulBoca, skew: true, new Vector2(4f, 4f));
            TvGraphics.Size(avatar, 66f, 66f);
            m_ChipInitial = TvGraphics.Label(avatar.transform, "Inicial", "?", 32f, UIColors.Crema, display: true);

            var who = TvGraphics.Column(chip.transform, "Quien", 0f, TextAnchor.MiddleLeft, fit: false);
            m_ChipName = TvGraphics.Label(who, "Nombre", string.Empty, 27f, UIColors.Crema, display: false, TextAlignmentOptions.Left);
            m_ChipRank = TvGraphics.Label(who, "Rango", string.Empty, 21f, UIColors.Celeste, display: false, TextAlignmentOptions.Left);

            var line = TvGraphics.New(chip.transform, "Linea");
            line.gameObject.AddComponent<Image>().color = new Color(UIColors.Crema.r, UIColors.Crema.g, UIColors.Crema.b, 0.2f);
            TvGraphics.Size(line, 2f, 54f);

            m_ChipCash = TvGraphics.Label(chip.transform, "Guita", string.Empty, 36f, UIColors.VerdeCancha, display: true);
            m_Chip.SetActive(false);
        }

        // ── Estado ────────────────────────────────────────────────────────────────────────────

        void RefreshModes()
        {
            var mode = ModeSelectorUI.PreferredMode;
            if (mode == m_ShownMode) return;
            m_ShownMode = mode;
            foreach (var entry in m_Modes)
            {
                bool on = entry.mode == mode;
                entry.frame.SetActive(on);
                entry.chosen.gameObject.SetActive(on);
            }
        }

        async void RefreshProfile()
        {
            if (m_ProfileAsked) return;
            var facade = Facade;
            if (facade == null || !facade.IsAuthenticated) return;
            m_ProfileAsked = true;

            string name = facade.Username;
            m_ChipName.text = name;
            m_ChipInitial.text = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
            m_ChipRank.text = string.Empty;
            m_ChipCash.text = string.Empty;
            m_Chip.SetActive(true);

            var profile = await facade.GetProfileAsync();
            if (this == null || m_ChipRank == null) return;
            if (profile == null || profile.is_guest)
            {
                m_ChipRank.text = "INVITADO";
                return;
            }

            m_ChipRank.text = $"{profile.rank.name.ToUpperInvariant()} · {profile.rank.respeto} de respeto";
            m_ChipCash.text = ExtractionRules.FormatMoney(profile.guita);
        }

        // ── Acciones ──────────────────────────────────────────────────────────────────────────

        static void Play()
        {
            var state = FindAnyObjectByType<ClientMainMenuState>();
            if (state != null) state.OnStartClicked();
        }

        static void CloseLobby()
        {
            FindAnyObjectByType<SessionUIMediator>()?.Hide();
            FindAnyObjectByType<IPUIMediator>()?.Hide();
        }

        static void OpenSettings()
        {
            var settings = FindAnyObjectByType<UISettingsCanvas>();
            if (settings != null) settings.ShowSettings(310);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }
    }
}
