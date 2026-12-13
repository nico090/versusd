using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.UI.Style;
using VersusD.MasterServer;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// "Mi bolso": la progresion de extraccion. Rango y respeto, la guita guardada, el kiosco
    /// para comprar equipo, que llevar a la proxima incursion (hasta dos cosas), las
    /// estadisticas y la tabla de los mejores.
    /// </summary>
    /// <remarks>
    /// <para>Un boton en el menu principal y una ventana encima. Todo lo decide el master server
    /// (<c>/profile/*</c>): esta pantalla pide y muestra, no calcula guita ni rangos.</para>
    ///
    /// <para>Los invitados ven el bolso vacio y el pedido de registrarse: su cuenta se borra sola
    /// y no tendria sentido dejarlos juntar algo que van a perder.</para>
    /// </remarks>
    public class BolsoUI : MonoBehaviour
    {
        /// <summary>Por encima de las pantallas del menu (100-150), por debajo de los popups.</summary>
        const int k_SortingOrder = 260;

        static BolsoUI s_Instance;

        RectTransform m_SafeArea;
        GameObject m_OpenButton;
        GameObject m_Window;
        RectTransform m_Body;

        // La columna de la izquierda (kiosco, ropero, fierros) va con scroll: el ropero solo ya
        // es mas alto que la tarjeta y se salia por abajo. Se guarda donde estaba al reconstruir
        // (cada compra rearma la pantalla), asi no salta arriba de todo.
        ScrollRect m_LeftScroll;
        float m_LeftScrollPos = 1f;
        Tab m_LeftScrollTab;
        TextMeshProUGUI m_Status;
        ProfileResponse m_Profile;
        LeaderboardResponse m_Leaders;
        bool m_Busy;

        enum Tab { Equipo, Ropa, Armas }

        Tab m_Tab;

        /// <summary>Si ya se trajo la ropa puesta de esta cuenta para <see cref="LocalWardrobe"/>.</summary>
        bool m_OutfitSynced;
        bool m_OutfitSyncing;

        public static void Install()
        {
            if (s_Instance != null) return;
            var host = new GameObject(nameof(BolsoUI));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<BolsoUI>();
        }

        static MasterServerFacade Facade =>
            FindAnyObjectByType<ConnectionManager>()?.MasterServerFacade;

        void Awake()
        {
            UIKit.Root(gameObject, nameof(BolsoUI), k_SortingOrder);
            m_SafeArea = SafeAreaFitter.Create(transform);
            BuildOpenButton();
        }

        void OnEnable() => SceneManager.activeSceneChanged += OnSceneChanged;

        void OnDisable() => SceneManager.activeSceneChanged -= OnSceneChanged;

        void Update()
        {
            var facade = Facade;
            bool show = SceneManager.GetActiveScene().name == "MainMenu" && facade != null && facade.IsAuthenticated && !facade.IsGuest && !HideOpenButton;
            bool inMenu = SceneManager.GetActiveScene().name == "MainMenu";
            if (m_OpenButton.activeSelf != show) m_OpenButton.SetActive(show);
            if (!inMenu && m_Window != null) Close();
            SyncOutfitOnLogin(facade);
        }

        // ── Ropa puesta para el Vestuario ─────────────────────────────────────────────────────

        /// <summary>
        /// Una vez por sesion, la ropa puesta de la cuenta, para que el Vestuario de CharSelect la
        /// muestre aunque nunca se abra el bolso. Un invitado va sin ropa.
        /// </summary>
        void SyncOutfitOnLogin(MasterServerFacade facade)
        {
            if (facade == null || !facade.IsAuthenticated)
            {
                m_OutfitSynced = false;
                return;
            }

            if (m_OutfitSynced || m_OutfitSyncing) return;
            if (facade.IsGuest)
            {
                LocalWardrobe.Clear();
                m_OutfitSynced = true;
                return;
            }

            _ = FetchOutfit(facade);
        }

        async Task FetchOutfit(MasterServerFacade facade)
        {
            m_OutfitSyncing = true;
            var profile = await facade.GetProfileAsync();
            m_OutfitSyncing = false;
            if (this == null) return;
            // Si fallo, se reintenta recien en la proxima sesion: no se martilla al master.
            m_OutfitSynced = true;
            SyncLocalOutfit(profile);
        }

        /// <summary>Pasa lo puesto del perfil a <see cref="LocalWardrobe"/>.</summary>
        static void SyncLocalOutfit(ProfileResponse profile)
        {
            if (profile == null) return;
            if (profile.is_guest)
            {
                LocalWardrobe.Clear();
                return;
            }

            LocalWardrobe.Set(WardrobeRules.FromIds(OutfitIds(profile)));
        }

        /// <summary>Las ranuras en el orden del master server.</summary>
        static readonly string[] k_Slots = { "cabeza", "torso", "piernas", "calzado" };

        static readonly string[] k_SlotNames = { "CABEZA", "TORSO", "PIERNAS", "CALZADO" };

        /// <summary>Lo puesto, una entrada por ranura en el orden de <see cref="k_Slots"/>.</summary>
        static string[] OutfitIds(ProfileResponse profile)
        {
            var ids = new string[k_Slots.Length];
            if (profile.outfit == null) return ids;
            foreach (var entry in profile.outfit)
            {
                int i = System.Array.IndexOf(k_Slots, entry.slot);
                if (i >= 0) ids[i] = entry.item;
            }

            return ids;
        }

        // ── Resultado de la incursion ─────────────────────────────────────────────────────────

        /// <summary>El bolso como estaba al entrar a la arena: contra eso se mide lo que paso.</summary>
        ProfileResponse m_Before;
        GameObject m_ResultCard;

        void OnSceneChanged(Scene from, Scene to)
        {
            if (m_ResultCard != null) Destroy(m_ResultCard);
            m_ResultCard = null;

            if (to.name == "BossRoom") _ = Snapshot();
            else if (to.name == "PostGame" && m_Before != null) _ = ShowResult();
        }

        async Task Snapshot()
        {
            var facade = Facade;
            m_Before = facade != null && facade.IsAuthenticated ? await facade.GetProfileAsync() : null;
            SyncLocalOutfit(m_Before);
            if (m_Before != null && m_Before.is_guest) m_Before = null;
        }

        /// <summary>
        /// En el final: si la partida fue una incursion que conto (el servidor dedicado la reporto),
        /// muestra cuanta guita entro, el respeto, si subio de rango y que equipo se perdio. El
        /// reporte llega unos segundos despues del final, asi que se pregunta un par de veces.
        /// </summary>
        async Task ShowResult()
        {
            var before = m_Before;
            m_Before = null;
            var facade = Facade;
            if (facade == null) return;

            ProfileResponse after = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                await Task.Delay(2000);
                if (this == null || SceneManager.GetActiveScene().name != "PostGame") return;
                after = await facade.GetProfileAsync();
                if (after != null && after.stats.raids > before.stats.raids) break;
                after = null;
            }

            if (after == null || this == null) return;
            BuildResultCard(before, after);
        }

        void BuildResultCard(ProfileResponse before, ProfileResponse after)
        {
            var card = UIKit.Card(m_SafeArea, "ResultadoBolso", new Vector2(460f, 0f), UIKit.Unit * 2.5f, UIKit.Unit);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(1f, 1f);
            // Mas abajo que la esquina: arriba a la derecha estan los botones de ajustes y salir,
            // y la tarjeta los tapaba (o quedaba atras de ellos).
            card.anchoredPosition = new Vector2(-24f, -190f);
            m_ResultCard = card.gameObject;

            bool extracted = after.stats.extractions > before.stats.extractions;
            var head = UIKit.Row(card, "Titulo", UIKit.Unit, 0f, TextAnchor.MiddleLeft);
            UIKit.Flexible(head, 52f, expandWidth: true);
            UIKit.Glyph(head, UIGlyphs.Backpack, UIColors.Oro, 36f);
            UIKit.Text(head, extracted ? "SALISTE CON EL BOTÍN" : "PERDISTE EL BOLSO", UIKit.TextStyle.Heading,
                TextAlignmentOptions.Left, extracted ? UIColors.VerdeCancha : UIColors.RojoFilete);

            int guita = after.guita - before.guita;
            int respeto = after.rank.respeto - before.rank.respeto;
            Line(card, "Guita", (guita >= 0 ? "+" : "−") + ExtractionRules.FormatMoney(Mathf.Abs(guita)),
                guita > 0 ? UIColors.VerdeCancha : UIColors.Crema);
            Line(card, "Respeto", respeto > 0 ? $"+{respeto}" : "0", respeto > 0 ? UIColors.Oro : UIColors.Crema);
            if (after.stats.wins > before.stats.wins)
            {
                Line(card, "Rey del puerto", "¡SÍ!", UIColors.Oro);
            }

            if (after.rank.name != before.rank.name)
            {
                Line(card, "Nuevo rango", after.rank.name.ToUpperInvariant(), UIColors.Oro);
            }

            // Si cayo, perdio todo lo que tenia elegido (el master ya lo saco del elegido).
            var lost = new List<string>();
            if (!extracted)
            {
                foreach (var id in before.loadout ?? new string[0]) lost.Add(NameOf(after, id));
            }

            if (lost.Count > 0)
            {
                Line(card, "Perdiste", string.Join(", ", lost), UIColors.RojoFilete);
            }

            Line(card, "En el bolso", ExtractionRules.FormatMoney(after.guita));
        }

        static string NameOf(ProfileResponse p, string id)
        {
            foreach (var item in p.catalog ?? new CatalogItem[0])
            {
                if (item.id == id) return item.name;
            }

            return id;
        }

        // ── Boton del menu ───────────────────────────────────────────────────────────────────

        void BuildOpenButton()
        {
            // Abajo a la izquierda: arriba esta el modo de juego y a la derecha el menu.
            float h = SafeAreaFitter.IsHandheld ? 96f : UIKit.ControlHeight;
            var button = UIKit.Button(m_SafeArea, "MI BOLSO", UIKit.Role.Secondary, Open, null, 300f, h);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(24f, 24f);
            rect.sizeDelta = new Vector2(300f, h);
            var glyph = UIKit.Glyph(rect, UIGlyphs.Backpack, UIColors.Oro, 34f);
            var g = (RectTransform)glyph.transform;
            g.anchorMin = g.anchorMax = new Vector2(0f, 0.5f);
            g.anchoredPosition = new Vector2(34f, 0f);
            m_OpenButton = button.gameObject;
            m_OpenButton.SetActive(false);
        }

        // ── Ventana ──────────────────────────────────────────────────────────────────────────

        /// <summary>Verdadero cuando otra pantalla ya tiene su propio boton de MI BOLSO (el Inicio).</summary>
        public static bool HideOpenButton;

        /// <summary>Hay bolso para mostrar: una cuenta registrada. Los invitados no tienen.</summary>
        public static bool Available
        {
            get
            {
                var facade = Facade;
                return facade != null && facade.IsAuthenticated && !facade.IsGuest;
            }
        }

        /// <summary>Abre la ventana del bolso desde otra pantalla.</summary>
        public static void OpenWindow()
        {
            if (!Available) return;
            if (s_Instance != null) s_Instance.Open();
        }

        void Open()
        {
            if (m_Window != null) return;

            var scrim = UIKit.Scrim(m_SafeArea, 0.8f);
            m_Window = scrim.gameObject;
            // El fondo ya trae su Button (UIKit.Scrim lo pone para frenar el click al juego): se
            // usa ese. Agregar otro devolvia null, porque un objeto admite un solo Selectable, y
            // la ventana quedaba a medio armar en "Cargando…".
            var button = scrim.GetComponent<Button>();
            if (button == null) button = scrim.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(Close);

            bool hand = SafeAreaFitter.IsHandheld;
            var card = UIKit.Card(scrim.transform, "Bolso", hand ? new Vector2(1760f, 980f) : new Vector2(1280f, 860f),
                UIKit.Unit * 3f, UIKit.Unit * 1.5f);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            // Que un click adentro de la ventana no la cierre.
            card.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;

            var header = UIKit.Row(card, "Encabezado", UIKit.Unit * 1.5f, 0f, TextAnchor.MiddleLeft);
            UIKit.Flexible(header, 72f, expandWidth: true);
            UIKit.Glyph(header, UIGlyphs.Backpack, UIColors.Oro, 48f);
            var title = UIKit.Text(header, "MI BOLSO", UIKit.TextStyle.Title, TextAlignmentOptions.Left);
            UIKit.Flexible((RectTransform)title.transform, expandWidth: true);
            var close = UIKit.Button(header, "CERRAR", UIKit.Role.Ghost, Close, UIIcons.Icon.Close, 220f);

            m_Status = UIKit.Text(card, string.Empty, UIKit.TextStyle.Caption, TextAlignmentOptions.Left, UIColors.RojoFilete);

            m_Body = UIKit.Column(card, "Cuerpo", UIKit.Unit * 1.5f, 0f, TextAnchor.UpperLeft);
            UIKit.Flexible(m_Body, -1f, expandWidth: true, flexibleHeight: 1f);
            UIKit.Text(m_Body, "Cargando…", UIKit.TextStyle.Body, TextAlignmentOptions.Left);

            _ = Refresh();
        }

        void Close()
        {
            if (m_Window != null) Destroy(m_Window);
            m_Window = null;
            m_Body = null;
        }

        async Task Refresh()
        {
            var facade = Facade;
            if (facade == null) return;
            m_Profile = await facade.GetProfileAsync();
            SyncLocalOutfit(m_Profile);
            m_Leaders = await facade.GetLeaderboardAsync(8);
            if (m_Window == null) return;
            if (m_Profile == null)
            {
                ShowError(facade.LastProfileError ?? "No se pudo traer el bolso.");
                return;
            }

            Rebuild();
        }

        void ShowError(string message)
        {
            if (m_Status != null) m_Status.text = message;
        }

        void Rebuild()
        {
            if (m_Body == null) return;
            for (int i = m_Body.childCount - 1; i >= 0; i--) Destroy(m_Body.GetChild(i).gameObject);

            var p = m_Profile;
            BuildSummary(p);

            if (p.is_guest)
            {
                UIKit.Text(m_Body, "Los invitados no guardan progreso. Registrate desde el inicio de sesión para " +
                    "juntar guita, subir de rango y equipar tu bolso.", UIKit.TextStyle.Body, TextAlignmentOptions.Left);
                return;
            }

            BuildTabs();

            bool hand = SafeAreaFitter.IsHandheld;
            var columns = UIKit.Row(m_Body, "Columnas", UIKit.Unit * 3f, 0f, TextAnchor.UpperLeft);
            UIKit.Flexible(columns, -1f, expandWidth: true, flexibleHeight: 1f);
            columns.GetComponent<HorizontalLayoutGroup>().childForceExpandHeight = true;

            if (m_LeftScroll != null && m_LeftScrollTab == m_Tab) m_LeftScrollPos = m_LeftScroll.verticalNormalizedPosition;
            else m_LeftScrollPos = 1f;
            m_LeftScrollTab = m_Tab;
            m_LeftScroll = UIKit.List(columns, "Kiosco", out var left, UIKit.Unit);
            left.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.UpperLeft;
            var right = UIKit.Column(columns, "Datos", UIKit.Unit, 0f, TextAnchor.UpperLeft);
            UIKit.Flexible(right, -1f, hand ? 620f : 480f);

            switch (m_Tab)
            {
                case Tab.Ropa: BuildWardrobe(left, p); break;
                case Tab.Armas: BuildWeapons(left, p); break;
                default: BuildKiosk(left, p); break;
            }

            BuildStats(right, p);
            BuildLeaders(right);

            // Vuelve a donde estaba, cuando el layout ya midio el contenido nuevo.
            Canvas.ForceUpdateCanvases();
            m_LeftScroll.verticalNormalizedPosition = m_LeftScrollPos;

            string footer = m_Tab == Tab.Ropa
                ? "La ropa es tuya para siempre y se ve en todos los modos. Las mejoras solo cuentan en la extracción."
                : "Lo que llevás entra en juego: si salís, vuelve al bolso; si caés, lo perdés. " +
                  "Cada incursión paga hasta $4.000, y cuenta una por minuto.";
            UIKit.Text(m_Body, footer, UIKit.TextStyle.Caption, TextAlignmentOptions.Left);
        }

        void BuildTabs()
        {
            var tabs = UIKit.Row(m_Body, "Pestanas", UIKit.Unit, 0f, TextAnchor.MiddleLeft);
            UIKit.Flexible(tabs, SafeAreaFitter.IsHandheld ? 96f : 72f, expandWidth: true);
            TabButton(tabs, Tab.Equipo, "EQUIPO");
            TabButton(tabs, Tab.Ropa, "ROPA");
            TabButton(tabs, Tab.Armas, "ARMAS");
        }

        void TabButton(RectTransform parent, Tab tab, string label)
        {
            bool active = m_Tab == tab;
            var button = UIKit.Button(parent, label, active ? UIKit.Role.Primary : UIKit.Role.Ghost, () =>
            {
                if (m_Tab == tab) return;
                m_Tab = tab;
                Rebuild();
            }, null, 240f);
            button.interactable = !m_Busy;
        }

        // ── Ropa ─────────────────────────────────────────────────────────────────────────────

        void BuildWardrobe(RectTransform parent, ProfileResponse p)
        {
            UIKit.Text(parent, "EL ROPERO", UIKit.TextStyle.Label, TextAlignmentOptions.Left, UIColors.Celeste);
            var owned = new HashSet<string>(p.wardrobe ?? new string[0]);
            var worn = new HashSet<string>(OutfitIds(p));
            float rowH = SafeAreaFitter.IsHandheld ? 108f : 84f;

            for (int s = 0; s < k_Slots.Length; s++)
            {
                UIKit.Text(parent, k_SlotNames[s], UIKit.TextStyle.Caption, TextAlignmentOptions.Left, UIColors.Oro);
                foreach (var item in p.wardrobe_catalog ?? new GarmentItem[0])
                {
                    if (item.slot != k_Slots[s]) continue;
                    bool has = owned.Contains(item.id);
                    bool wearing = worn.Contains(item.id);

                    var row = UIKit.Strip(parent, item.id, wearing ? UIColors.AzulBoca : UIColors.Panel, rowH);
                    UIKit.Glyph(row, GlyphFor(item.icon), wearing ? UIColors.Oro : UIColors.Crema, 36f);

                    var info = UIKit.Column(row, "Info", 2f, 0f, TextAnchor.MiddleLeft);
                    UIKit.Flexible(info, expandWidth: true);
                    UIKit.Text(info, item.name.ToUpperInvariant(), UIKit.TextStyle.Label, TextAlignmentOptions.Left);
                    UIKit.Text(info, item.description, UIKit.TextStyle.Caption, TextAlignmentOptions.Left);

                    string id = item.id, slot = item.slot;
                    if (has)
                    {
                        // Puesta: un click se la saca. En otra ranura no se puede poner: el master lo frena.
                        var wear = UIKit.Button(row, wearing ? "PUESTA" : "PONER",
                            wearing ? UIKit.Role.Positive : UIKit.Role.Secondary,
                            () => _ = Wear(slot, wearing ? "" : id), null, 200f);
                        wear.interactable = !m_Busy;
                    }
                    else
                    {
                        var buy = UIKit.Button(row, ExtractionRules.FormatMoney(item.price), UIKit.Role.Primary,
                            () => _ = BuyGarment(id), null, 200f);
                        buy.interactable = p.guita >= item.price && !m_Busy;
                    }
                }
            }
        }

        // ── Armas ────────────────────────────────────────────────────────────────────────────

        void BuildWeapons(RectTransform parent, ProfileResponse p)
        {
            UIKit.Text(parent, "LOS FIERROS", UIKit.TextStyle.Label, TextAlignmentOptions.Left, UIColors.Celeste);
            UIKit.Text(parent, "Solo para la extracción. Se elige una para entrar; si caés, la perdés.",
                UIKit.TextStyle.Caption, TextAlignmentOptions.Left, UIColors.Oro);
            float rowH = SafeAreaFitter.IsHandheld ? 120f : 96f;
            string chosen = p.weapon ?? "";

            foreach (var item in p.weapon_catalog ?? new CatalogItem[0])
            {
                int owned = Owned(p, item.id);
                bool carrying = chosen == item.id;

                var row = UIKit.Strip(parent, item.id, carrying ? UIColors.AzulBoca : UIColors.Panel, rowH);
                UIKit.Glyph(row, GlyphFor(item.icon), carrying ? UIColors.Oro : UIColors.Crema, 40f);

                var info = UIKit.Column(row, "Info", 2f, 0f, TextAnchor.MiddleLeft);
                UIKit.Flexible(info, expandWidth: true);
                UIKit.Text(info, owned > 0 ? $"{item.name.ToUpperInvariant()}  ×{owned}" : item.name.ToUpperInvariant(),
                    UIKit.TextStyle.Label, TextAlignmentOptions.Left);
                UIKit.Text(info, item.description, UIKit.TextStyle.Caption, TextAlignmentOptions.Left);

                string id = item.id;
                if (owned > 0)
                {
                    var take = UIKit.Button(row, carrying ? "LA LLEVO" : "LLEVAR",
                        carrying ? UIKit.Role.Positive : UIKit.Role.Secondary,
                        () => _ = ChooseWeapon(carrying ? "" : id), null, 200f);
                    take.interactable = !m_Busy;
                }

                var buy = UIKit.Button(row, ExtractionRules.FormatMoney(item.price), UIKit.Role.Primary,
                    () => _ = Buy(id), null, 200f);
                buy.interactable = p.guita >= item.price && !m_Busy;
            }
        }

        void BuildSummary(ProfileResponse p)
        {
            var strip = UIKit.Strip(m_Body, "Resumen", UIColors.Panel, 96f);
            UIKit.Glyph(strip, UIGlyphs.Crown, UIColors.Oro, 44f);
            var rank = UIKit.Column(strip, "Rango", 2f, 0f, TextAnchor.MiddleLeft);
            UIKit.Flexible(rank, expandWidth: true);
            UIKit.Text(rank, p.rank.name.ToUpperInvariant(), UIKit.TextStyle.Heading, TextAlignmentOptions.Left, UIColors.Oro);
            string next = string.IsNullOrEmpty(p.rank.next_name)
                ? $"{p.rank.respeto} de respeto · el rango más alto"
                : $"{p.rank.respeto} / {p.rank.next_at} de respeto para {p.rank.next_name}";
            UIKit.Text(rank, next, UIKit.TextStyle.Caption, TextAlignmentOptions.Left);

            UIKit.Glyph(strip, UIGlyphs.Cash, UIColors.VerdeCancha, 44f);
            UIKit.Text(strip, ExtractionRules.FormatMoney(p.guita), UIKit.TextStyle.Title, TextAlignmentOptions.Right, UIColors.Crema);
        }

        void BuildKiosk(RectTransform parent, ProfileResponse p)
        {
            UIKit.Text(parent, "EL KIOSCO", UIKit.TextStyle.Label, TextAlignmentOptions.Left, UIColors.Celeste);
            var loadout = new HashSet<string>(p.loadout ?? new string[0]);
            float rowH = SafeAreaFitter.IsHandheld ? 120f : 96f;

            foreach (var item in p.catalog ?? new CatalogItem[0])
            {
                int owned = Owned(p, item.id);
                bool carrying = loadout.Contains(item.id);

                var row = UIKit.Strip(parent, item.id, carrying ? UIColors.AzulBoca : UIColors.Panel, rowH);
                UIKit.Glyph(row, GlyphFor(item.icon), carrying ? UIColors.Oro : UIColors.Crema, 40f);

                var info = UIKit.Column(row, "Info", 2f, 0f, TextAnchor.MiddleLeft);
                UIKit.Flexible(info, expandWidth: true);
                UIKit.Text(info, owned > 0 ? $"{item.name.ToUpperInvariant()}  ×{owned}" : item.name.ToUpperInvariant(),
                    UIKit.TextStyle.Label, TextAlignmentOptions.Left);
                UIKit.Text(info, item.description, UIKit.TextStyle.Caption, TextAlignmentOptions.Left);

                string id = item.id;
                if (owned > 0)
                {
                    bool full = !carrying && loadout.Count >= p.max_loadout;
                    var take = UIKit.Button(row, carrying ? "LO LLEVO" : "LLEVAR",
                        carrying ? UIKit.Role.Positive : UIKit.Role.Secondary, () => _ = ToggleLoadout(id), null, 200f);
                    take.interactable = !full && !m_Busy;
                }

                var buy = UIKit.Button(row, ExtractionRules.FormatMoney(item.price), UIKit.Role.Primary,
                    () => _ = Buy(id), null, 200f);
                buy.interactable = p.guita >= item.price && !m_Busy;
            }

            UIKit.Text(parent, $"Llevás {loadout.Count} de {p.max_loadout}.", UIKit.TextStyle.Caption, TextAlignmentOptions.Left);
        }

        void BuildStats(RectTransform parent, ProfileResponse p)
        {
            UIKit.Text(parent, "TUS NÚMEROS", UIKit.TextStyle.Label, TextAlignmentOptions.Left, UIColors.Celeste);
            var s = p.stats;
            Line(parent, "Incursiones", s.raids.ToString());
            Line(parent, "Saliste", s.extractions.ToString());
            Line(parent, "Caíste", s.deaths.ToString());
            Line(parent, "Rey del puerto", s.wins.ToString());
            Line(parent, "Bajas", s.kills.ToString());
            Line(parent, "Mejor botín", ExtractionRules.FormatMoney(s.best_haul));
            Line(parent, "Racha (mejor)", $"{s.streak} ({s.best_streak})");
        }

        void BuildLeaders(RectTransform parent)
        {
            UIKit.Spacer(parent, UIKit.Unit);
            UIKit.Text(parent, "LOS QUE MÁS PESAN", UIKit.TextStyle.Label, TextAlignmentOptions.Left, UIColors.Celeste);
            var entries = m_Leaders?.entries;
            if (entries == null || entries.Length == 0)
            {
                UIKit.Text(parent, "Todavía nadie salió con nada.", UIKit.TextStyle.Caption, TextAlignmentOptions.Left);
                return;
            }

            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                Line(parent, $"{i + 1}. {e.username}  <size=80%><color=#{ColorUtility.ToHtmlStringRGB(UIColors.Celeste)}>{e.rank}</color></size>",
                    e.respeto.ToString(), i == 0 ? UIColors.Oro : UIColors.Crema);
            }
        }

        static void Line(RectTransform parent, string label, string value, Color? valueColor = null)
        {
            var row = UIKit.Row(parent, label, UIKit.Unit, 0f, TextAnchor.MiddleLeft);
            UIKit.Flexible(row, 36f, expandWidth: true);
            var l = UIKit.Text(row, label, UIKit.TextStyle.Body, TextAlignmentOptions.Left);
            UIKit.Flexible((RectTransform)l.transform, expandWidth: true);
            UIKit.Text(row, value, UIKit.TextStyle.Label, TextAlignmentOptions.Right, valueColor ?? UIColors.Crema);
        }

        static int Owned(ProfileResponse p, string id)
        {
            if (p.stash == null) return 0;
            foreach (var entry in p.stash)
            {
                if (entry.id == id) return entry.count;
            }

            return 0;
        }

        static string GlyphFor(string icon)
        {
            switch (icon)
            {
                case "medical-cross": return UIGlyphs.MedicalCross;
                case "run": return UIGlyphs.Run;
                case "hand-stop": return UIGlyphs.HandStop;
                case "shield": return UIGlyphs.Shield;
                // Ropa: la fuente de iconos esta recortada, asi que las prendas comparten glifo.
                case "hat":
                case "baseball":
                case "shirt":
                case "jacket":
                case "sun":
                    return UIGlyphs.Shirt;
                case "shoe":
                case "beach":
                    return UIGlyphs.Run;
                // Armas.
                case "target": return UIGlyphs.Target;
                case "flame": return UIGlyphs.Flame;
                case "sparkles": return UIGlyphs.Meteor;
                default: return UIGlyphs.Backpack;
            }
        }

        // ── Acciones ─────────────────────────────────────────────────────────────────────────

        Task Buy(string id) => Run(f => f.BuyAsync(id), "No se pudo comprar.");

        Task BuyGarment(string id) => Run(f => f.BuyGarmentAsync(id), "No se pudo comprar.");

        Task Wear(string slot, string id) => Run(f => f.SetOutfitAsync(slot, id), "No se pudo cambiar la ropa.");

        Task ChooseWeapon(string id) => Run(f => f.SetWeaponAsync(id), "No se pudo elegir el arma.");

        /// <summary>Una llamada que devuelve el perfil nuevo: bloquea los botones mientras tanto y redibuja.</summary>
        async Task Run(System.Func<MasterServerFacade, Task<ProfileResponse>> call, string fallbackError)
        {
            if (m_Busy) return;
            m_Busy = true;
            var facade = Facade;
            var result = facade != null ? await call(facade) : null;
            m_Busy = false;
            if (this == null) return;
            if (result == null)
            {
                ShowError(facade?.LastProfileError ?? fallbackError);
                return;
            }

            m_Profile = result;
            SyncLocalOutfit(result);
            ShowError(string.Empty);
            Rebuild();
        }

        async Task ToggleLoadout(string id)
        {
            if (m_Busy || m_Profile == null) return;
            var items = new List<string>(m_Profile.loadout ?? new string[0]);
            if (!items.Remove(id)) items.Add(id);

            m_Busy = true;
            var facade = Facade;
            var result = facade != null ? await facade.SetLoadoutAsync(items.ToArray()) : null;
            m_Busy = false;
            if (result == null)
            {
                ShowError(facade?.LastProfileError ?? "No se pudo cambiar el equipo.");
                return;
            }

            m_Profile = result;
            ShowError(string.Empty);
            Rebuild();
        }
    }
}
