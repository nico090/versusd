using Mirror;
using TMPro;
using VersusD.Gameplay.UI.Style;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.GameState;
using UnityEngine;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// La HUD propia del modo extraccion: cuanto llevas encima, el avance de la salida, hacia
    /// donde queda la salida abierta mas cercana y para que barra jugas.
    /// </summary>
    /// <remarks>
    /// <para>Del lado del cliente y de solo lectura. Todo sale de la fila propia en
    /// <see cref="NetworkGameState.Scores"/> (encontrada por PlayerId, porque un cliente remoto no
    /// conoce su connectionId) y de <see cref="NetworkGameState.Zones"/>.</para>
    ///
    /// <para>Arriba a la izquierda, como el cartel de ubicacion de una transmision (ver
    /// <see cref="BuildChrome"/>). En deathmatch no se muestra.</para>
    /// </remarks>
    public class RaidHUD : MonoBehaviour
    {
        /// <summary>Encima de la HUD, debajo del menu de pausa, igual que el cartel de zona.</summary>
        const int k_SortingOrder = 205;

        static RaidHUD s_Instance;

        static readonly Color k_Money = new Color(0.95f, 0.72f, 0.02f);   // Oro
        static readonly Color k_Good = new Color(0.36f, 0.78f, 0.45f);   // verde cancha, claro para leerse en tinta
        static readonly Color k_Bad = new Color(0.93f, 0.36f, 0.30f);   // rojo filete, claro

        CanvasGroup m_Group;
        TextMeshProUGUI m_Barra;
        TextMeshProUGUI m_Main;
        TextMeshProUGUI m_Detail;
        RectTransform m_BarRow;
        Image m_BarFill;
        RectTransform m_ArrowRow;
        RectTransform m_Arrow;
        TextMeshProUGUI m_ArrowLabel;

        NetworkGameState m_GameState;
        ServerCharacter m_Local;

        public static void Install()
        {
            if (s_Instance != null)
            {
                return;
            }

            var host = new GameObject(nameof(RaidHUD));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<RaidHUD>();
        }

        void Awake()
        {
            BuildChrome();
        }

        /// <summary>
        /// Transmision (direccion A): un cartel oscuro con el filo celeste, arriba a la izquierda
        /// en PC (el retrato del jugador baja a la esquina de abajo) y debajo del retrato en el
        /// celular, donde abajo van el joystick y los botones.
        /// </summary>
        void BuildChrome()
        {
            UIKit.Root(gameObject, nameof(RaidHUD), k_SortingOrder);
            var area = SafeAreaFitter.Create(transform);
            bool handheld = SafeAreaFitter.IsHandheld;
            const float width = 400f;

            var card = TvGraphics.Row(area, "RaidCard", 0f, TextAnchor.UpperLeft);
            TvGraphics.Pin(card, new Vector2(0f, 1f), handheld ? new Vector2(24f, -250f) : new Vector2(24f, -24f));
            TvGraphics.Bar(card, "Filo", UIColors.Celeste, 6f);
            var plate = TvGraphics.Plate(card, "Placa", HudSkin.PanelColor, skew: false, new Vector2(16f, 10f));
            var column = TvGraphics.Column(plate.transform, "Contenido", 4f, TextAnchor.UpperLeft, fit: false);

            m_Barra = TvGraphics.Label(column, "Donde", string.Empty, 22f, UIColors.Crema, display: true, TextAlignmentOptions.Left);
            m_Main = TvGraphics.Label(column, "Lleva", string.Empty, 32f, k_Money, display: true, TextAlignmentOptions.Left);
            m_Detail = TvGraphics.Label(column, "Detalle", string.Empty, 16f, HudSkin.TextDim, display: false, TextAlignmentOptions.Left);
            m_Detail.font = UIFonts.Body;
            m_Detail.enableWordWrapping = true;
            Width(m_Detail.rectTransform, width);

            // Barra de avance de la salida.
            m_BarRow = TvGraphics.New(column, "ExtractBar");
            Width(m_BarRow, width, 10f);
            var back = m_BarRow.gameObject.AddComponent<Image>();
            back.color = new Color(1f, 1f, 1f, 0.15f);
            back.raycastTarget = false;

            var fillRect = UIKit.NewRect(m_BarRow, "Fill");
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.pivot = new Vector2(0f, 0.5f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            m_BarFill = fillRect.gameObject.AddComponent<Image>();
            m_BarFill.color = k_Good;
            m_BarFill.raycastTarget = false;

            // Flecha a la salida mas cercana.
            m_ArrowRow = TvGraphics.Row(column, "ExitArrow", 8f, TextAnchor.MiddleLeft, fit: false);
            var arrowImage = UIKit.Icon(m_ArrowRow, UIIcons.Icon.Forward, ZoneRules.ColorFor(ZoneKind.Extraction), 28f);
            m_Arrow = arrowImage.rectTransform;
            arrowImage.raycastTarget = false;
            Width(m_Arrow, 28f, 28f);
            m_ArrowLabel = TvGraphics.Label(m_ArrowRow, "Salida", string.Empty, 17f,
                ZoneRules.ColorFor(ZoneKind.Extraction), display: false, TextAlignmentOptions.Left);

            m_Group = card.gameObject.AddComponent<CanvasGroup>();
            m_Group.alpha = 0f;
            m_Group.blocksRaycasts = false;
            m_Group.interactable = false;
        }

        static void Width(RectTransform rect, float width, float height = -1f)
        {
            var element = rect.GetComponent<LayoutElement>();
            if (element == null) element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.minWidth = width;
            if (height > 0f)
            {
                element.preferredHeight = height;
                element.minHeight = height;
            }
        }

        void Update()
        {
            bool show = Refresh();
            m_Group.alpha = Mathf.MoveTowards(m_Group.alpha, show ? 1f : 0f, Time.deltaTime * 6f);
        }

        /// <summary>Actualiza la tarjeta. Devuelve si hay que mostrarla.</summary>
        bool Refresh()
        {
            if (m_GameState == null)
            {
                m_GameState = FindAnyObjectByType<NetworkGameState>();
                if (m_GameState == null)
                {
                    m_Local = null;
                    return false;
                }
            }

            if (!m_GameState.IsExtraction || m_GameState.Phase == MatchPhase.PreGame)
            {
                return false;
            }

            if (!TryGetLocalEntry(out var entry))
            {
                return false;
            }

            var barra = ClubColors.At(entry.Club);
            m_Barra.text = WhereAndGear();
            m_Barra.color = ClubColors.ReadableOnDark(barra);

            bool extracting = false;
            bool pointAtExit = false;

            switch (entry.Status)
            {
                case RaidStatus.InRaid:
                    m_Main.text = $"LLEVÁS {ExtractionRules.FormatMoney(entry.Carried)}";
                    m_Main.color = k_Money;
                    extracting = entry.ExtractProgress > 0;
                    if (m_GameState.Phase == MatchPhase.Warmup)
                    {
                        m_Detail.text = "Juntá botín y salí por una salida abierta. Si caés, perdés todo lo que llevás.";
                    }
                    else if (extracting)
                    {
                        m_Detail.text = $"SALIENDO… {entry.ExtractProgress}%  ·  Si te pegan, vuelve a cero";
                    }
                    else
                    {
                        m_Detail.text = m_GameState.Phase == MatchPhase.DoubleKills
                            ? "¡Cae la cana! Lo que no saques, lo perdés"
                            : "Solo cuenta lo que sacás por una salida";
                    }

                    pointAtExit = m_GameState.Phase != MatchPhase.Warmup;
                    break;

                case RaidStatus.Extracted:
                    m_Main.text = $"SALISTE CON {ExtractionRules.FormatMoney(entry.Score)}";
                    m_Main.color = k_Good;
                    m_Detail.text = "Ya estás afuera. Esperá a que termine la incursión.";
                    break;

                case RaidStatus.Down:
                    m_Main.text = "CAÍSTE";
                    m_Main.color = k_Bad;
                    m_Detail.text = "Soltaste el bolso. Alguien se lo va a llevar.";
                    break;

                case RaidStatus.Caught:
                    m_Main.text = "TE AGARRÓ LA CANA";
                    m_Main.color = k_Bad;
                    m_Detail.text = "Seguías adentro cuando terminó el reloj.";
                    break;

                default:
                    return false;
            }

            SetActive(m_BarRow, extracting);
            if (extracting)
            {
                m_BarFill.rectTransform.anchorMax = new Vector2(entry.ExtractProgress / 100f, 1f);
            }

            SetActive(m_ArrowRow, pointAtExit && !extracting && UpdateArrow());
            return true;
        }

        /// <summary>
        /// Apunta la flecha a la salida abierta mas cercana, relativa a hacia donde mira la camara.
        /// Devuelve false si no hay salida abierta o no se sabe donde esta el jugador.
        /// </summary>
        bool UpdateArrow()
        {
            if (m_Local == null || m_Local.physicsWrapper == null)
            {
                m_Local = LocalCharacter();
            }

            var camera = Camera.main;
            if (m_Local == null || m_Local.physicsWrapper == null || camera == null)
            {
                return false;
            }

            var position = m_Local.physicsWrapper.Transform.position;
            int index = ExtractionLogic.FindOpenExit(position, m_GameState.Zones, NetworkTime.time);
            if (index < 0)
            {
                m_ArrowLabel.text = "No hay salidas abiertas";
                m_Arrow.gameObject.SetActive(false);
                return true;
            }

            m_Arrow.gameObject.SetActive(true);

            var exit = m_GameState.Zones[index];
            var toExit = exit.Position - position;
            toExit.y = 0f;
            float meters = toExit.magnitude;

            var forward = camera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f)
            {
                forward = camera.transform.up;
                forward.y = 0f;
            }

            // El icono apunta a la derecha; derecho adelante en pantalla es 90 grados.
            float angle = Vector3.SignedAngle(forward, toExit, Vector3.up);
            m_Arrow.localRotation = Quaternion.Euler(0f, 0f, 90f - angle);

            m_ArrowLabel.text = meters <= exit.Radius
                ? "ESTÁS EN LA SALIDA"
                : $"SALIDA A {Mathf.RoundToInt(meters)} m";
            return true;
        }

        bool TryGetLocalEntry(out ScoreEntry entry)
        {
            entry = default;
            string localPlayerId = ClientAuthPayload.Current?.PlayerId;
            if (string.IsNullOrEmpty(localPlayerId))
            {
                return false;
            }

            foreach (var e in m_GameState.Scores)
            {
                if (e.PlayerId == localPlayerId)
                {
                    entry = e;
                    return true;
                }
            }

            return false;
        }

        static ServerCharacter LocalCharacter()
        {
            if (NetworkClient.localPlayer == null)
            {
                return null;
            }

            // El avatar no es el player object de la conexion (ese es el PersistentPlayer), asi
            // que se busca entre los objetos que este cliente controla.
            foreach (var identity in NetworkClient.spawned.Values)
            {
                if (identity != null && identity.isOwned
                    && identity.TryGetComponent(out ServerCharacter character)
                    && !character.IsNpc)
                {
                    return character;
                }
            }

            return null;
        }

        static void SetActive(Component c, bool active)
        {
            if (c.gameObject.activeSelf != active)
            {
                c.gameObject.SetActive(active);
            }
        }

        void OnDestroy()
        {
            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }

        /// <summary>
        /// "EN EL MUELLE · BOTIQUÍN + MANOPLA": donde esta parado (el puerto es por sectores) y el
        /// equipo con que entro. El equipo lo lee de la SyncVar del personaje, sin preguntarle a nadie.
        /// </summary>
        static string WhereAndGear()
        {
            var character = LocalCharacter();
            if (character == null) return "TUS COLORES";

            string where = ArenaBuilder.TryGetPlayBounds(out var min, out var max)
                ? "EN " + ArenaLayout.SectorName(ArenaLayout.SectorAt(min, max, character.transform.position))
                : "TUS COLORES";

            if (character.Loadout == LoadoutItems.None) return where;

            var gear = new System.Collections.Generic.List<string>();
            if ((character.Loadout & LoadoutItems.Botiquin) != 0) gear.Add("BOTIQUÍN");
            if ((character.Loadout & LoadoutItems.Zapatillas) != 0) gear.Add("ZAPATILLAS");
            if ((character.Loadout & LoadoutItems.Manopla) != 0) gear.Add("MANOPLA");
            if ((character.Loadout & LoadoutItems.Seguro) != 0) gear.Add("SEGURO");
            return where + "  ·  " + string.Join(" + ", gear);
        }
    }
}
