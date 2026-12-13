using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameState;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// El selector de equipo: ademas de la clase, cada jugador elige con que barra juega. Se ve en
    /// el menu principal (elige el preferido, guardado en esta maquina) y en la sala (lo manda al
    /// servidor).
    /// </summary>
    /// <remarks>
    /// <para>El preferido se manda solo al entrar a una sala, una vez por sala. El servidor valida
    /// el indice y quien lo pide (<see cref="NetworkCharSelection.CmdSetClub"/>), y lo lleva a la
    /// arena por <see cref="ClubSettings"/>: de ahi salen la camiseta, el color en la tabla y el
    /// nombre en la tabla final.</para>
    ///
    /// <para>Cada uno elige el suyo, y dos pueden elegir el mismo: es todos contra todos, la
    /// barra es identidad y no bando.</para>
    /// </remarks>
    public class ClubSelectorUI : MonoBehaviour
    {
        const int k_SortingOrder = 150;
        const float k_LookupSeconds = 0.5f;
        const string k_PreferredClubKey = "VersusD.PreferredClub";

        static ClubSelectorUI s_Instance;

        CanvasGroup m_Group;
        TextMeshProUGUI m_Name;
        Image m_Primary;
        Image m_Secondary;

        NetworkCharSelection m_Selection;
        float m_NextLookup;
        int m_Shown = -1;
        uint m_PreferenceAppliedTo;

        /// <summary>El equipo preferido de esta maquina, o -1 si nunca eligio.</summary>
        /// <summary>Como <see cref="ModeSelectorUI.Hidden"/>: la tarjeta no se ve, la preferencia se aplica igual.</summary>
        public static bool Hidden;

        public static int PreferredClub
        {
            get
            {
                int stored = PlayerPrefs.GetInt(k_PreferredClubKey, -1);
                return ClubColors.IsValid(stored) ? stored : -1;
            }
            set
            {
                PlayerPrefs.SetInt(k_PreferredClubKey, value);
                PlayerPrefs.Save();
            }
        }

        public static void Install()
        {
            if (s_Instance != null)
            {
                return;
            }

            var host = new GameObject(nameof(ClubSelectorUI));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<ClubSelectorUI>();
        }

        void Awake()
        {
            UIKit.Root(gameObject, nameof(ClubSelectorUI), k_SortingOrder);

            var card = UIKit.Card(transform, "ClubCard", new Vector2(440f, 0f), UIKit.Unit * 2f, UIKit.Unit);
            // Abajo a la izquierda: arriba esta el modo, y el centro es de los asientos.
            card.anchorMin = new Vector2(0f, 0f);
            card.anchorMax = new Vector2(0f, 0f);
            card.pivot = new Vector2(0f, 0f);
            card.anchoredPosition = new Vector2(24f, 24f);

            UIKit.Text(card, "TU EQUIPO", UIKit.TextStyle.Caption, TextAlignmentOptions.Left);

            var row = UIKit.Row(card, "Elegir", UIKit.Unit, 0f, TextAnchor.MiddleLeft);
            UIKit.Button(row, "<", UIKit.Role.Secondary, () => Step(-1), null, 64f);

            m_Primary = Swatch(row);
            m_Secondary = Swatch(row);

            m_Name = UIKit.Text(row, string.Empty, UIKit.TextStyle.Heading, TextAlignmentOptions.Left);
            m_Name.enableWordWrapping = false;
            m_Name.enableAutoSizing = true;
            m_Name.fontSizeMin = 14f;
            m_Name.fontSizeMax = 26f;
            var nameElement = m_Name.GetComponent<LayoutElement>();
            if (nameElement == null) nameElement = m_Name.gameObject.AddComponent<LayoutElement>();
            nameElement.preferredWidth = 200f;

            UIKit.Button(row, ">", UIKit.Role.Secondary, () => Step(+1), null, 64f);

            m_Group = card.gameObject.AddComponent<CanvasGroup>();
            m_Group.alpha = 0f;
            m_Group.blocksRaycasts = false;
            m_Group.interactable = false;
        }

        static Image Swatch(Transform parent)
        {
            var rect = UIKit.NewRect(parent, "Color");
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = ToonMenuSkin.ButtonFillSprite;
            image.type = Image.Type.Sliced;
            image.raycastTarget = false;
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = 22f;
            element.preferredHeight = 40f;
            ToonMenuSkin.AddOverlay(rect.gameObject, "Ink", ToonMenuSkin.ButtonOutlineSprite, ToonMenuSkin.Ink);
            return image;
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

            int club;
            if (inRoom && TryGetLocalPlayer(out var me))
            {
                // Al entrar, el preferido de esta maquina, una sola vez por sala.
                int preferred = PreferredClub;
                if (m_PreferenceAppliedTo != m_Selection.netId)
                {
                    m_PreferenceAppliedTo = m_Selection.netId;
                    if (preferred >= 0 && m_Selection.ClubOf(me) != preferred)
                    {
                        m_Selection.CmdSetClub((byte)preferred);
                    }
                }

                club = m_Selection.ClubOf(me);
            }
            else
            {
                club = PreferredClub >= 0 ? PreferredClub : 0;
            }

            if (club != m_Shown)
            {
                Show(club);
            }
        }

        bool TryGetLocalPlayer(out NetworkCharSelection.SessionPlayerState me)
        {
            // Por PlayerId: un cliente remoto no conoce su connectionId.
            string local = ClientAuthPayload.Current?.PlayerId;
            foreach (var player in m_Selection.sessionPlayers)
            {
                if (!string.IsNullOrEmpty(local) && player.PlayerId == local)
                {
                    me = player;
                    return true;
                }
            }

            me = default;
            return false;
        }

        void Show(int club)
        {
            m_Shown = club;
            var barra = ClubColors.At(club);
            // Solo los colores: el texto dice que es, no de quien es.
            m_Name.text = "TUS COLORES";
            m_Name.color = ClubColors.ReadableOnDark(barra);
            m_Primary.color = barra.Primary;
            m_Secondary.color = barra.Secondary;
        }

        void Step(int direction)
        {
            int current = m_Shown >= 0 ? m_Shown : 0;
            int next = ((current + direction) % ClubColors.All.Length + ClubColors.All.Length) % ClubColors.All.Length;
            PreferredClub = next;
            Show(next);

            bool inRoom = m_Selection != null && m_Selection.netId != 0 && !m_Selection.IsSessionClosed;
            if (inRoom)
            {
                m_Selection.CmdSetClub((byte)next);
            }
        }

        void SetVisible(bool visible)
        {
            m_Group.alpha = visible ? 1f : 0f;
            m_Group.blocksRaycasts = visible;
            m_Group.interactable = visible;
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
