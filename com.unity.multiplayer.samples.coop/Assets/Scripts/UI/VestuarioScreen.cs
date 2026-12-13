using System.Collections.Generic;
using System.Text;
using Mirror;
using TMPro;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.GameState;
using VersusD.Gameplay.UI.Style;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// La eleccion de personaje como un vestuario de transmision (direccion A): los cuatro puestos
    /// a la izquierda, el elegido en camara al centro con su zocalo de nombre, sus poderes y tus
    /// colores a la derecha, la barra (quien esta en la sala) abajo y el LISTO en oro.
    /// </summary>
    /// <remarks>
    /// <para>No cambia la logica: elegir un puesto es <see cref="ClientCharSelectState.OnPlayerClickedSeat"/>
    /// y LISTO es <see cref="ClientCharSelectState.OnPlayerClickedReady"/>, lo mismo que hacian los
    /// asientos del sample. La pantalla del sample queda apagada (sus canvas, no sus objetos), asi
    /// que su estado interno sigue andando.</para>
    ///
    /// <para><b>La camara.</b> El personaje que muestra la escena se filma con una camara propia
    /// a una textura: su capa pasa a <see cref="k_PreviewLayer"/> y la camara solo ve esa capa,
    /// con encuadre calculado del tamano del modelo. Asi no depende de donde dejo el sample la
    /// camara de la escena ni de lo que haya detras.</para>
    ///
    /// <para>Cada puesto tiene dos asientos (chico y chica). Se elige el primero que no tenga
    /// cerrado otro jugador.</para>
    /// </remarks>
    public class VestuarioScreen : MonoBehaviour
    {
        const string k_Scene = "CharSelect";
        const int k_SortingOrder = 120;

        /// <summary>Capa que solo ve la camara del vestuario. La 31 no la usa nadie en el proyecto.</summary>
        const int k_PreviewLayer = 31;

        static VestuarioScreen s_Instance;

        /// <summary>Verdadero mientras el vestuario esta en pantalla.</summary>
        public static bool Active { get; private set; }

        /// <summary>Lo fijo de cada puesto, en el orden de la pantalla.</summary>
        static readonly (CharacterTypeEnum type, string number, string role, string blurb)[] k_Puestos =
        {
            (CharacterTypeEnum.Tank, "2", "TANQUE · PALO Y BOMBO", "Ancho y bajo, de hombros cuadrados: el que banca la parada."),
            (CharacterTypeEnum.Archer, "9", "DE LEJOS · PIEDRAS", "Alto y largo: se lo ve de lejos, como tira él."),
            (CharacterTypeEnum.Mage, "10", "EL QUE ARMA · MOLOTOV", "Compacto y cabezón: el que arma la jugada."),
            (CharacterTypeEnum.Rogue, "7", "PÍCARO · FACA", "Finito y con gorro: entra y sale sin que lo vean."),
        };

        class PuestoCard
        {
            public int Index;
            public Button Button;
            public GameObject Frame;
            public Image Badge;
            public TextMeshProUGUI Number;
            public TextMeshProUGUI Status;
            public CanvasGroup Group;
        }

        RectTransform m_Root;
        readonly List<PuestoCard> m_Cards = new List<PuestoCard>();

        TextMeshProUGUI m_Count;
        Image m_ModePlate;
        TextMeshProUGUI m_ModeName;
        GameObject m_ModeSwitch;
        TextMeshProUGUI m_ModeHint;

        RawImage m_Screen;
        GameObject m_Empty;
        TextMeshProUGUI m_LowerName;
        TextMeshProUGUI m_LowerRole;
        TextMeshProUGUI m_LowerBlurb;
        GameObject m_LowerThird;
        GameObject m_Kickoff;

        RectTransform m_Powers;
        string m_PowersFor;

        Image m_ColorPrimary;
        Image m_ColorSecondary;
        TextMeshProUGUI m_ColorName;

        RectTransform m_Barra;
        string m_BarraSignature;

        Button m_Ready;
        TextMeshProUGUI m_ReadyLabel;
        Image m_ReadyImage;

        NetworkCharSelection m_Selection;
        Camera m_Camera;
        string m_LastFilmDiag;
        float m_ProbeAt;

        /// <summary>
        /// Diagnostico: cuantos pixeles de la imagen no son el fondo, y el alfa promedio. Si da
        /// cero, la camara no dibujo al muñeco; si da pixeles pero se ve vacio, es la pantalla.
        /// </summary>
        void ProbeTexture()
        {
            if (m_Texture == null || m_Camera == null) return;
            var previous = RenderTexture.active;
            var read = new Texture2D(m_Texture.width, m_Texture.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = m_Texture;
                read.ReadPixels(new Rect(0, 0, m_Texture.width, m_Texture.height), 0, 0);
                read.Apply();
                var pixels = read.GetPixels32();
                Color32 bg = m_Camera.backgroundColor;
                int drawn = 0;
                float alpha = 0f;
                for (int i = 0; i < pixels.Length; i += 7)
                {
                    var c = pixels[i];
                    alpha += c.a;
                    if (Mathf.Abs(c.r - bg.r) + Mathf.Abs(c.g - bg.g) + Mathf.Abs(c.b - bg.b) > 24) drawn++;
                }

                int samples = (pixels.Length + 6) / 7;
                Debug.Log($"[Vestuario] imagen: {drawn * 100f / samples:0.0}% dibujado, alfa medio {alpha / samples / 255f:0.00}, " +
                          $"camara={m_Camera.transform.position} pantalla={(m_Screen != null && m_Screen.enabled && m_Screen.isActiveAndEnabled)} " +
                          $"rect={(m_Screen != null ? m_Screen.rectTransform.rect.size.ToString() : "-")}");
            }
            finally
            {
                RenderTexture.active = previous;
                Destroy(read);
            }
        }
        Light m_Light;
        RenderTexture m_Texture;
        float m_NextHide;

        public static void Install()
        {
            if (s_Instance != null) return;
            var host = new GameObject(nameof(VestuarioScreen));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<VestuarioScreen>();
        }

        void Update()
        {
            bool inScene = SceneManager.GetActiveScene().name == k_Scene;
            if (!inScene)
            {
                if (Active) Leave();
                return;
            }

            if (m_Selection == null) m_Selection = FindAnyObjectByType<NetworkCharSelection>();
            if (m_Root == null) Build();
            if (!Active)
            {
                Active = true;
                m_Root.gameObject.SetActive(true);
                m_BarraSignature = null;
                m_PowersFor = null;
            }

            if (Time.unscaledTime >= m_NextHide)
            {
                m_NextHide = Time.unscaledTime + 0.5f;
                HideSampleScreen();
            }

            if (m_Selection == null || m_Selection.netId == 0) return;

            Refresh();
            Film();
        }

        void Leave()
        {
            Active = false;
            if (m_Root != null) m_Root.gameObject.SetActive(false);
            if (m_Camera != null) Destroy(m_Camera.gameObject);
            m_Selection = null;
        }

        /// <summary>
        /// Apaga los canvas de la eleccion del sample (asientos, ficha de clase, boton de listo).
        /// Se apaga el Canvas y no el objeto: <see cref="ClientCharSelectState"/> sigue prendiendo y
        /// apagando sus partes como siempre, sin que se vean.
        /// </summary>
        static void HideSampleScreen()
        {
            var canvases = new HashSet<Canvas>();
            foreach (var seat in FindObjectsByType<UICharSelectPlayerSeat>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var c = seat.GetComponentInParent<Canvas>(true);
                if (c != null) canvases.Add(c.rootCanvas);
            }

            foreach (var box in FindObjectsByType<UICharSelectClassInfoBox>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var c = box.GetComponentInParent<Canvas>(true);
                if (c != null) canvases.Add(c.rootCanvas);
            }

            foreach (var canvas in canvases)
            {
                if (canvas.GetComponentInParent<UIKitBuilt>(true) != null) continue;
                canvas.enabled = false;
                var raycaster = canvas.GetComponent<GraphicRaycaster>();
                if (raycaster != null) raycaster.enabled = false;
            }
        }

        // ── Armado ────────────────────────────────────────────────────────────────────────────

        void Build()
        {
            m_Root = TvGraphics.Screen(gameObject, "Vestuario", k_SortingOrder, out _);
            UIKit.Mark(m_Root.gameObject);
            TvGraphics.Backdrop(m_Root);
            var area = SafeAreaFitter.Create(m_Root);

            BuildTopBar(area);
            BuildPuestos(area);
            BuildCamera(area);
            BuildRight(area);
            BuildBarra(area);
        }

        void BuildTopBar(RectTransform area)
        {
            var bar = TvGraphics.Row(area, "Arriba", 0f, TextAnchor.MiddleLeft);
            TvGraphics.Pin(bar, new Vector2(0f, 1f), new Vector2(48f, -36f));

            var tag = TvGraphics.Plate(bar, "Rotulo", UIColors.RojoFilete, skew: false, new Vector2(20f, 8f));
            TvGraphics.Label(tag.transform, "Texto", "VESTUARIO", 34f, UIColors.Crema, display: true);
            var count = TvGraphics.Plate(bar, "Cuantos", UIColors.Tinta, skew: false, new Vector2(20f, 8f));
            m_Count = TvGraphics.Label(count.transform, "Texto", string.Empty, 24f, UIColors.Crema, display: false);
            m_ModePlate = TvGraphics.Plate(bar, "Modo", UIColors.Oro, skew: false, new Vector2(20f, 8f));
            m_ModeName = TvGraphics.Label(m_ModePlate.transform, "Texto", string.Empty, 34f, UIColors.Tinta, display: true);

            var spacer = TvGraphics.New(bar, "Espacio");
            TvGraphics.Size(spacer, 18f, 10f);

            m_ModeSwitch = TvGraphics.Button(bar, "CambiarModo", "CAMBIAR MODO", UIGlyphs.Refresh, UIColors.AzulBoca, 58f, 22f,
                SwitchMode, display: false).gameObject;
            m_ModeHint = TvGraphics.Label(bar, "Pista", "El modo lo elige el que abrió la sala", 21f, HudSkin.TextDim,
                display: false, TextAlignmentOptions.Left);

            var leave = TvGraphics.Button(area, "Salir", "SALIR DE LA SALA", UIGlyphs.DoorExit, UIColors.Panel, 58f, 22f,
                LeaveRoom, display: false);
            var leaveRect = (RectTransform)leave.transform;
            TvGraphics.Pin(leaveRect, new Vector2(1f, 1f), new Vector2(-48f, -36f));
            var fit = leave.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        void BuildPuestos(RectTransform area)
        {
            var column = TvGraphics.Column(area, "Puestos", 14f, TextAnchor.UpperLeft);
            TvGraphics.Pin(column, new Vector2(0f, 1f), new Vector2(48f, -140f));
            TvGraphics.Label(column, "Titulo", "ELEGÍ TU PUESTO", 30f, UIColors.Celeste, display: true, TextAlignmentOptions.Left);

            for (int i = 0; i < k_Puestos.Length; i++)
            {
                int index = i;
                var p = k_Puestos[i];
                var rect = TvGraphics.New(column, "Puesto " + p.type);
                var image = rect.gameObject.AddComponent<Image>();
                image.color = UIColors.Panel;
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                var colors = button.colors;
                colors.highlightedColor = new Color(1.18f, 1.18f, 1.25f, 1f);
                button.colors = colors;
                button.onClick.AddListener(() => PickPuesto(index));
                TvGraphics.Size(rect, 560f, 150f);

                var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.padding = new RectOffset(20, 20, 18, 18);
                layout.spacing = 20f;
                layout.childAlignment = TextAnchor.MiddleLeft;
                layout.childControlWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandWidth = false;
                layout.childForceExpandHeight = false;

                var badge = TvGraphics.Plate(rect, "Numero", UIColors.Oro, skew: true, new Vector2(6f, 4f));
                TvGraphics.Size(badge, 108f, 108f);
                var number = TvGraphics.Label(badge.transform, "Texto", p.number, 56f, UIColors.Tinta, display: true);

                var text = TvGraphics.Column(rect, "Texto", 2f, TextAnchor.MiddleLeft, fit: false);
                TvGraphics.Size(text, flexibleWidth: 1f);
                TvGraphics.Label(text, "Nombre", FootballNames.Name(p.type.ToString().ToUpperInvariant()), 44f,
                    UIColors.Crema, display: true, TextAlignmentOptions.Left);
                TvGraphics.Label(text, "Rol", p.role, 20f, UIColors.Celeste, display: false, TextAlignmentOptions.Left);
                var status = TvGraphics.Label(text, "Estado", string.Empty, 19f, UIColors.Oro, display: false, TextAlignmentOptions.Left);

                m_Cards.Add(new PuestoCard
                {
                    Index = index,
                    Button = button,
                    Frame = TvGraphics.Frame(rect, UIColors.Oro, 5f),
                    Badge = badge,
                    Number = number,
                    Status = status,
                    Group = rect.gameObject.AddComponent<CanvasGroup>(),
                });
            }
        }

        void BuildCamera(RectTransform area)
        {
            var frame = TvGraphics.New(area, "Camara");
            frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0f, 1f);
            frame.anchoredPosition = new Vector2(640f, -140f);
            frame.sizeDelta = new Vector2(620f, 790f);
            var back = frame.gameObject.AddComponent<Image>();
            back.color = UIColors.Panel;

            m_Screen = TvGraphics.New(frame, "Imagen").gameObject.AddComponent<RawImage>();
            UIKit.Stretch(m_Screen.rectTransform);
            m_Screen.raycastTarget = false;
            m_Screen.enabled = false;

            // El retrato 2D del personaje elegido. La camara que filmaba el modelo 3D salia en
            // negro (el diagnostico daba la imagen entera vacia), asi que va el retrato fijo.
            m_Portrait = TvGraphics.New(frame, "Retrato").gameObject.AddComponent<Image>();
            UIKit.Stretch(m_Portrait.rectTransform);
            m_Portrait.preserveAspect = true;
            m_Portrait.raycastTarget = false;
            m_Portrait.enabled = false;

            var tag = TvGraphics.Row(frame, "EnCamara", 8f, TextAnchor.MiddleLeft);
            TvGraphics.Pin(tag, new Vector2(0f, 1f), new Vector2(0f, 0f));
            var red = TvGraphics.Plate(tag, "Rojo", UIColors.RojoFilete, skew: false, new Vector2(14f, 6f), 8f);
            TvGraphics.Label(red.transform, "Punto", "•", 26f, UIColors.Crema, display: false);
            TvGraphics.Label(red.transform, "Texto", "EN CÁMARA", 22f, UIColors.Crema, display: true);

            m_Empty = TvGraphics.Label(frame, "Vacio", "ELEGÍ UN PUESTO", 40f,
                new Color(UIColors.Crema.r, UIColors.Crema.g, UIColors.Crema.b, 0.5f), display: true).gameObject;
            UIKit.Stretch((RectTransform)m_Empty.transform);

            // El zocalo de nombre, como el de un jugador en la tele.
            var lower = TvGraphics.Column(frame, "Zocalo", 0f, TextAnchor.LowerLeft);
            TvGraphics.Pin(lower, new Vector2(0f, 0f), new Vector2(-16f, 24f));
            var namePlate = TvGraphics.Plate(lower, "Nombre", UIColors.Oro, skew: true, new Vector2(22f, 2f));
            m_LowerName = TvGraphics.Label(namePlate.transform, "Texto", string.Empty, 56f, UIColors.Tinta, display: true);
            var rolePlate = TvGraphics.Plate(lower, "Rol", UIColors.Tinta, skew: false, new Vector2(20f, 8f));
            var roleColumn = TvGraphics.Column(rolePlate.transform, "Lineas", 2f, TextAnchor.UpperLeft, fit: false);
            m_LowerRole = TvGraphics.Label(roleColumn, "Rol", string.Empty, 21f, UIColors.Celeste, display: false, TextAlignmentOptions.Left);
            m_LowerBlurb = TvGraphics.Label(roleColumn, "Texto", string.Empty, 19f, UIColors.Crema, display: false, TextAlignmentOptions.Left);
            m_LowerBlurb.font = UIFonts.Body;
            m_LowerBlurb.enableWordWrapping = true;
            TvGraphics.Size(m_LowerBlurb, 520f);
            m_LowerThird = lower.gameObject;
            m_LowerThird.SetActive(false);

            var kickoff = TvGraphics.Row(frame, "Arranca");
            TvGraphics.Pin(kickoff, new Vector2(0.5f, 0.5f), Vector2.zero);
            var plate = TvGraphics.Plate(kickoff, "Placa", UIColors.VerdeCancha, skew: true, new Vector2(30f, 8f));
            TvGraphics.Label(plate.transform, "Texto", "¡A LA CANCHA!", 54f, UIColors.Crema, display: true);
            m_Kickoff = kickoff.gameObject;
            m_Kickoff.SetActive(false);
        }

        void BuildRight(RectTransform area)
        {
            var column = TvGraphics.Column(area, "Derecha", 14f, TextAnchor.UpperLeft);
            TvGraphics.Pin(column, new Vector2(1f, 1f), new Vector2(-48f, -140f));
            const float width = 580f;

            TvGraphics.Label(column, "Titulo", "PODERES", 30f, UIColors.Celeste, display: true, TextAlignmentOptions.Left);
            m_Powers = TvGraphics.Column(column, "Lista", 10f, TextAnchor.UpperLeft, fit: false);
            TvGraphics.Size(m_Powers, width);

            var spacer = TvGraphics.New(column, "Espacio");
            TvGraphics.Size(spacer, width, 8f);

            TvGraphics.Label(column, "Colores", "TUS COLORES", 30f, UIColors.Celeste, display: true, TextAlignmentOptions.Left);
            var row = TvGraphics.Row(column, "Selector", 12f, TextAnchor.MiddleLeft, fit: false);
            TvGraphics.Size(row, width, 76f);
            TvGraphics.Button(row, "Anterior", null, UIGlyphs.ChevronLeft, UIColors.Panel, 76f, 30f, () => StepColor(-1),
                skew: true, width: 84f, alignment: TextAnchor.MiddleCenter);
            var swatches = TvGraphics.Row(row, "Muestra", 0f, TextAnchor.MiddleCenter, fit: false);
            m_ColorPrimary = SwatchPart(swatches);
            m_ColorSecondary = SwatchPart(swatches);
            m_ColorName = TvGraphics.Label(row, "Nombre", string.Empty, 26f, UIColors.Crema, display: false, TextAlignmentOptions.Left);
            TvGraphics.Size(m_ColorName, flexibleWidth: 1f);
            TvGraphics.Button(row, "Siguiente", null, UIGlyphs.ChevronRight, UIColors.Panel, 76f, 30f, () => StepColor(1),
                skew: true, width: 84f, alignment: TextAnchor.MiddleCenter);

            m_Ready = TvGraphics.Button(area, "Listo", "¡LISTO!", UIGlyphs.Check, UIColors.Oro, 112f, 52f, Ready,
                display: true, width: width, alignment: TextAnchor.MiddleCenter);
            var readyRect = (RectTransform)m_Ready.transform;
            TvGraphics.Pin(readyRect, new Vector2(1f, 0f), new Vector2(-48f, 44f));
            readyRect.sizeDelta = new Vector2(width, 112f);
            m_ReadyLabel = TvGraphics.LabelOf(m_Ready);
            m_ReadyImage = (Image)m_Ready.targetGraphic;
        }

        static Image SwatchPart(RectTransform parent)
        {
            var rect = TvGraphics.New(parent, "Parte");
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            TvGraphics.Size(rect, 40f, 64f);
            return image;
        }

        void BuildBarra(RectTransform area)
        {
            var column = TvGraphics.Column(area, "Barra", 8f, TextAnchor.LowerLeft);
            TvGraphics.Pin(column, new Vector2(0f, 0f), new Vector2(48f, 44f));
            TvGraphics.Label(column, "Titulo", "LA BARRA", 26f, UIColors.Celeste, display: true, TextAlignmentOptions.Left);
            m_Barra = TvGraphics.Row(column, "Lista", 10f, TextAnchor.MiddleLeft, fit: false);
        }

        // ── Estado ────────────────────────────────────────────────────────────────────────────

        void Refresh()
        {
            var players = m_Selection.sessionPlayers;
            string localId = ClientAuthPayload.Current?.PlayerId;
            int localIndex = -1;
            for (int i = 0; i < players.Count; i++)
            {
                if (!string.IsNullOrEmpty(localId) && players[i].PlayerId == localId) { localIndex = i; break; }
            }

            var me = localIndex >= 0 ? players[localIndex] : default;
            bool seated = localIndex >= 0 && me.SeatIdx >= 0 && me.SeatState != NetworkCharSelection.SeatState.Inactive;
            bool locked = seated && me.SeatState == NetworkCharSelection.SeatState.LockedIn;
            bool closed = m_Selection.IsSessionClosed;
            int myPuesto = seated ? PuestoOfSeat(me.SeatIdx) : -1;
            var avatars = m_Selection.AvatarConfiguration;
            m_PortraitSprite = seated && avatars != null && me.SeatIdx < avatars.Length && avatars[me.SeatIdx] != null
                ? avatars[me.SeatIdx].Portrait
                : null;

            // Arriba.
            m_Count.text = players.Count == 1 ? "1 EN LA SALA" : $"{players.Count} EN LA SALA";
            var mode = m_Selection.Mode;
            var accent = mode == GameMode.Extraction ? UIColors.Oro : mode == GameMode.Football ? UIColors.VerdeCancha : UIColors.AzulBoca;
            m_ModePlate.color = accent;
            m_ModeName.color = TvGraphics.InkFor(accent);
            m_ModeName.text = MatchSettings.DisplayName(mode);
            bool leader = !string.IsNullOrEmpty(localId) && localId == m_Selection.LeaderPlayerId;
            m_ModeSwitch.SetActive(leader && !closed && !locked);
            m_ModeHint.gameObject.SetActive(!leader);

            // Colores.
            int club = localIndex >= 0 ? m_Selection.ClubOf(me) : Mathf.Max(0, ClubSelectorUI.PreferredClub);
            var barra = ClubColors.At(club);
            m_ColorPrimary.color = barra.Primary;
            m_ColorSecondary.color = barra.Secondary;
            m_ColorName.text = barra.Name.ToUpperInvariant();

            // El retrato dibujado del puesto, con la ropa de la barra. Si faltara, el de fabrica.
            var drawn = myPuesto >= 0 ? UIRetratos.For(myPuesto, barra.Primary, barra.Secondary) : null;
            if (drawn != null) m_PortraitSprite = drawn;

            // Puestos.
            foreach (var card in m_Cards)
            {
                bool mine = card.Index == myPuesto;
                bool full = !mine && FreeSeat(card.Index, me, localIndex) < 0;
                card.Frame.SetActive(mine);
                card.Badge.color = barra.Primary;
                card.Number.color = barra.Secondary == barra.Primary ? TvGraphics.InkFor(barra.Primary) : barra.Secondary;
                card.Button.interactable = !locked && !closed && !full;
                card.Group.alpha = full ? 0.45f : 1f;
                card.Status.text = mine ? (locked ? "LISTO PARA SALIR" : "ELEGIDO · TOCÁ LISTO") : full ? "OCUPADO" : TakenBy(card.Index, localIndex);
            }

            // Camara y zocalo.
            m_Empty.SetActive(myPuesto < 0 && !closed);
            m_LowerThird.SetActive(myPuesto >= 0 && !closed);
            m_Kickoff.SetActive(closed);
            if (myPuesto >= 0)
            {
                var p = k_Puestos[myPuesto];
                m_LowerName.text = FootballNames.Name(p.type.ToString().ToUpperInvariant());
                m_LowerRole.text = p.role;
                m_LowerBlurb.text = p.blurb;
            }

            RefreshPowers(seated ? me.SeatIdx : -1);
            RefreshBarra(players, localId);

            // LISTO.
            m_Ready.interactable = seated && !closed;
            m_ReadyLabel.text = locked ? "CANCELAR" : "¡LISTO!";
            var fill = locked ? UIColors.Panel : UIColors.Oro;
            var colors = m_Ready.colors;
            colors.normalColor = fill;
            colors.selectedColor = fill;
            colors.highlightedColor = Color.Lerp(fill, Color.white, 0.18f);
            m_Ready.colors = colors;
            var ink = TvGraphics.InkFor(fill);
            foreach (var t in m_Ready.GetComponentsInChildren<TextMeshProUGUI>()) t.color = ink;
        }

        int PuestoOfSeat(int seat)
        {
            var avatars = m_Selection.AvatarConfiguration;
            if (avatars == null || seat < 0 || seat >= avatars.Length || avatars[seat] == null) return -1;
            var type = avatars[seat].CharacterClass.CharacterType;
            for (int i = 0; i < k_Puestos.Length; i++)
            {
                if (k_Puestos[i].type == type) return i;
            }

            return -1;
        }

        /// <summary>Un asiento del puesto que no haya cerrado otro, o -1.</summary>
        int FreeSeat(int puesto, NetworkCharSelection.SessionPlayerState me, int localIndex)
        {
            var avatars = m_Selection.AvatarConfiguration;
            for (int seat = 0; avatars != null && seat < avatars.Length; seat++)
            {
                if (PuestoOfSeat(seat) != puesto) continue;
                if (localIndex >= 0 && me.SeatIdx == seat) return seat;
                if (!LockedByOther(seat, localIndex)) return seat;
            }

            return -1;
        }

        bool LockedByOther(int seat, int localIndex)
        {
            var players = m_Selection.sessionPlayers;
            for (int i = 0; i < players.Count; i++)
            {
                if (i == localIndex) continue;
                if (players[i].SeatIdx == seat && players[i].SeatState == NetworkCharSelection.SeatState.LockedIn) return true;
            }

            return false;
        }

        string TakenBy(int puesto, int localIndex)
        {
            var players = m_Selection.sessionPlayers;
            var names = new List<string>();
            for (int i = 0; i < players.Count; i++)
            {
                if (i == localIndex || players[i].SeatState == NetworkCharSelection.SeatState.Inactive) continue;
                if (PuestoOfSeat(players[i].SeatIdx) == puesto) names.Add(players[i].PlayerName);
            }

            return names.Count == 0 ? string.Empty : "TAMBIÉN: " + string.Join(", ", names);
        }

        void RefreshPowers(int seat)
        {
            string key = seat.ToString();
            if (key == m_PowersFor) return;
            m_PowersFor = key;

            for (int i = m_Powers.childCount - 1; i >= 0; i--) Destroy(m_Powers.GetChild(i).gameObject);

            var avatars = m_Selection.AvatarConfiguration;
            if (seat < 0 || avatars == null || seat >= avatars.Length || avatars[seat] == null)
            {
                var hint = TvGraphics.Label(m_Powers, "Pista", "Elegí un puesto para ver lo que tira.", 22f, HudSkin.TextDim,
                    display: false, TextAlignmentOptions.Left);
                hint.font = UIFonts.Body;
                return;
            }

            var cls = avatars[seat].CharacterClass;
            var skills = new[] { cls.Skill1, cls.Skill2, cls.Skill3 };
            bool first = true;
            foreach (var skill in skills)
            {
                if (skill == null || skill.Config == null) continue;
                string source = skill.Config.DisplayedName;
                var row = TvGraphics.Row(m_Powers, "Poder", 16f, TextAnchor.MiddleLeft, fit: false);
                var color = first ? UIColors.Oro : UIColors.AzulBoca;
                var icon = TvGraphics.Plate(row, "Icono", color, skew: true, new Vector2(6f, 4f));
                TvGraphics.Size(icon, 84f, 84f);
                var glyph = UIPowerIcons.For(source) ?? UIGlyphs.Bolt;
                TvGraphics.Label(icon.transform, "Glifo", glyph, 42f, TvGraphics.InkFor(color), display: false).font = UIFonts.Icons;

                var text = TvGraphics.Column(row, "Texto", 0f, TextAnchor.MiddleLeft, fit: false);
                TvGraphics.Size(text, 470f);
                TvGraphics.Label(text, "Nombre", (first ? "CLICK · " : string.Empty) + FootballNames.Name(source).ToUpperInvariant(), 28f,
                    UIColors.Crema, display: true, TextAlignmentOptions.Left);
                var desc = TvGraphics.Label(text, "Texto", FootballNames.Description(source, skill.Config.Description), 18f,
                    HudSkin.TextDim, display: false, TextAlignmentOptions.Left);
                desc.font = UIFonts.Body;
                desc.enableWordWrapping = true;
                TvGraphics.Size(desc, 470f);
                first = false;
            }
        }

        void RefreshBarra(SyncList<NetworkCharSelection.SessionPlayerState> players, string localId)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                sb.Append(p.PlayerName).Append('|').Append(p.SeatIdx).Append('|').Append((int)p.SeatState).Append('|')
                    .Append(m_Selection.ClubOf(p)).Append(';');
            }

            string signature = sb.ToString();
            if (signature == m_BarraSignature) return;
            m_BarraSignature = signature;

            for (int i = m_Barra.childCount - 1; i >= 0; i--) Destroy(m_Barra.GetChild(i).gameObject);
            for (int i = 0; i < players.Count && i < 8; i++)
            {
                var p = players[i];
                bool me = !string.IsNullOrEmpty(localId) && p.PlayerId == localId;
                bool ready = p.SeatState == NetworkCharSelection.SeatState.LockedIn;
                var barra = ClubColors.At(m_Selection.ClubOf(p));

                var chip = TvGraphics.Plate(m_Barra, "Jugador", me ? UIColors.AzulBoca : UIColors.Panel, skew: false,
                    new Vector2(12f, 8f), 10f);
                var dot = TvGraphics.Plate(chip.transform, "Color", barra.Primary, skew: true, new Vector2(2f, 2f));
                TvGraphics.Size(dot, 34f, 34f);
                int puesto = PuestoOfSeat(p.SeatIdx);
                TvGraphics.Label(dot.transform, "Numero", puesto >= 0 ? k_Puestos[puesto].number : "?", 20f,
                    TvGraphics.InkFor(barra.Primary), display: true);
                var name = TvGraphics.Label(chip.transform, "Nombre", p.PlayerName, 21f, UIColors.Crema, display: false);
                name.overflowMode = TextOverflowModes.Ellipsis;
                TvGraphics.Size(name, flexibleWidth: 0f).preferredWidth = Mathf.Min(160f, name.preferredWidth);
                var state = TvGraphics.Label(chip.transform, "Estado", ready ? UIGlyphs.Check : UIGlyphs.Clock, 22f,
                    ready ? UIColors.VerdeCancha : HudSkin.TextDim, display: false);
                state.font = UIFonts.Icons;
            }
        }

        // ── Camara ────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Filma al personaje que la escena tiene prendido: lo pasa a la capa del vestuario y
        /// encuadra de cuerpo entero, de frente, con una luz propia.
        /// </summary>
        Image m_Portrait;
        Sprite m_PortraitSprite;

        /// <summary>Muestra el retrato 2D del personaje elegido (en vez de filmar el modelo).</summary>
        void Film()
        {
            bool show = m_PortraitSprite != null && m_LowerThird.activeSelf;
            if (m_Portrait.sprite != m_PortraitSprite) m_Portrait.sprite = m_PortraitSprite;
            m_Portrait.enabled = show;
            m_Screen.enabled = false;
        }

        /// <summary>La camara del modelo 3D. Sin usar: salia en negro. Queda por si se arregla.</summary>
        void Film3D()
        {
            var parent = GameObject.Find("AvatarGraphicsParent");
            Animator shown = null;
            if (parent != null)
            {
                foreach (Transform child in parent.transform)
                {
                    if (!child.gameObject.activeInHierarchy) continue;
                    shown = child.GetComponentInChildren<Animator>();
                    if (shown != null) break;
                }
            }

            bool visible = shown != null && m_LowerThird.activeSelf;
            m_Screen.enabled = visible;
            bool framed = false;
            Bounds bounds = default;
            if (visible)
            {
                EnsureCamera();
                SetLayer(shown.transform, k_PreviewLayer);
                framed = TryBounds(shown.transform, out bounds);
            }

            // Diagnostico: una linea cada vez que cambia lo que se filma.
            string diag = $"muñeco={(shown != null ? shown.name : "ninguno")} zocalo={m_LowerThird.activeSelf} encuadre={framed}";
            if (diag != m_LastFilmDiag)
            {
                m_LastFilmDiag = diag;
                Debug.Log($"[Vestuario] {diag} padre={(parent != null)} centro={bounds.center} tamaño={bounds.size}");
                if (framed) m_ProbeAt = Time.unscaledTime + 0.5f;
            }

            if (m_ProbeAt > 0f && Time.unscaledTime >= m_ProbeAt)
            {
                m_ProbeAt = 0f;
                ProbeTexture();
            }

            if (!framed) return;
            var forward = shown.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.back;
            forward.Normalize();

            // De cuerpo entero con aire arriba y abajo para el zocalo: el alto que se ve es 1.5
            // veces el del modelo, y el centro un poco mas abajo que el del cuerpo.
            float height = Mathf.Max(0.5f, bounds.size.y) * 1.5f;
            float distance = height * 0.5f / Mathf.Tan(m_Camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var target = bounds.center - Vector3.up * bounds.size.y * 0.12f;
            // Un poco de tres cuartos: de frente plano se ve como una foto de documento.
            var side = Quaternion.AngleAxis(18f, Vector3.up) * forward;
            m_Camera.transform.position = target + side * distance + Vector3.up * bounds.size.y * 0.08f;
            m_Camera.transform.LookAt(target);
            m_Light.transform.position = m_Camera.transform.position + Vector3.up * 1.5f + m_Camera.transform.right * 1.2f;
            m_Light.transform.LookAt(bounds.center);
        }

        void EnsureCamera()
        {
            if (m_Camera != null) return;
            if (m_Texture == null)
            {
                // Sin canal alfa: la RawImage usa el alfa de la textura, y los shaders toon de los
                // personajes pueden escribir alfa 0 (en la escena no importa, son opacos). Con
                // ARGB32 el muñeco quedaba transparente y se veia solo el panel de atras.
                var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
                    ? RenderTextureFormat.RGB111110Float
                    : RenderTextureFormat.RGB565;
                m_Texture = new RenderTexture(620, 790, 24, format) { name = "Vestuario", antiAliasing = 4 };
            }

            var go = new GameObject("CamaraVestuario");
            SceneManager.MoveGameObjectToScene(go, SceneManager.GetActiveScene());
            m_Camera = go.AddComponent<Camera>();
            m_Camera.cullingMask = 1 << k_PreviewLayer;
            m_Camera.clearFlags = CameraClearFlags.SolidColor;
            m_Camera.backgroundColor = UIColors.Panel;
            m_Camera.fieldOfView = 26f;
            m_Camera.nearClipPlane = 0.1f;
            m_Camera.farClipPlane = 50f;
            m_Camera.targetTexture = m_Texture;
            m_Screen.texture = m_Texture;

            var lightGO = new GameObject("LuzVestuario");
            lightGO.transform.SetParent(go.transform, false);
            m_Light = lightGO.AddComponent<Light>();
            m_Light.type = LightType.Spot;
            m_Light.spotAngle = 60f;
            m_Light.range = 20f;
            m_Light.intensity = 6f;
            m_Light.color = new Color(1f, 0.95f, 0.86f);
            m_Light.shadows = LightShadows.None;
        }

        static void SetLayer(Transform root, int layer)
        {
            if (root.gameObject.layer != layer) root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++) SetLayer(root.GetChild(i), layer);
        }

        static bool IsFinite(Vector3 v) => !float.IsNaN(v.x + v.y + v.z) && !float.IsInfinity(v.x + v.y + v.z);

        static bool TryBounds(Transform root, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            // Solo el cuerpo (las mallas con huesos): lo que se le cuelga en runtime (gorro, equipo,
            // utileria) no decide el encuadre. Una sola pieza con un tamaño raro alejaba la camara
            // hasta dejar el cuadro vacio.
            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!r.enabled) continue;
                var b = r.bounds;
                if (!IsFinite(b.center) || !IsFinite(b.size) || b.size.magnitude > 20f) continue;
                if (!any) { bounds = b; any = true; }
                else bounds.Encapsulate(b);
            }

            return any;
        }

        // ── Acciones ──────────────────────────────────────────────────────────────────────────

        void PickPuesto(int puesto)
        {
            var state = ClientCharSelectState.Instance;
            if (state == null || m_Selection == null) return;

            var players = m_Selection.sessionPlayers;
            string localId = ClientAuthPayload.Current?.PlayerId;
            int localIndex = -1;
            for (int i = 0; i < players.Count; i++)
            {
                if (!string.IsNullOrEmpty(localId) && players[i].PlayerId == localId) { localIndex = i; break; }
            }

            var me = localIndex >= 0 ? players[localIndex] : default;
            int seat = FreeSeat(puesto, me, localIndex);
            if (seat >= 0 && !(localIndex >= 0 && me.SeatIdx == seat && me.SeatState != NetworkCharSelection.SeatState.Inactive))
            {
                state.OnPlayerClickedSeat(seat);
            }
        }

        static void Ready()
        {
            ClientCharSelectState.Instance?.OnPlayerClickedReady();
        }

        void SwitchMode()
        {
            if (m_Selection == null) return;
            var next = MatchSettings.Next(m_Selection.Mode);
            ModeSelectorUI.PreferredMode = next;
            m_Selection.CmdSetMode(next);
        }

        void StepColor(int direction)
        {
            int count = ClubColors.All.Length;
            int current = Mathf.Max(0, ClubSelectorUI.PreferredClub);
            if (m_Selection != null)
            {
                string localId = ClientAuthPayload.Current?.PlayerId;
                foreach (var p in m_Selection.sessionPlayers)
                {
                    if (!string.IsNullOrEmpty(localId) && p.PlayerId == localId) current = m_Selection.ClubOf(p);
                }
            }

            int next = ((current + direction) % count + count) % count;
            ClubSelectorUI.PreferredClub = next;
            if (m_Selection != null && m_Selection.netId != 0 && !m_Selection.IsSessionClosed)
            {
                m_Selection.CmdSetClub((byte)next);
            }
        }

        static void LeaveRoom()
        {
            FindAnyObjectByType<ConnectionManager>()?.RequestShutdown();
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
            if (m_Texture != null) m_Texture.Release();
        }
    }
}
