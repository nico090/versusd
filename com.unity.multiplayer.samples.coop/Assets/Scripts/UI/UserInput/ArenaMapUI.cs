using System.Collections.Generic;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.GameState;
using VersusD.Gameplay.UI;
using VersusD.Gameplay.UI.Style;
using VersusD.Gameplay.Configuration;

namespace VersusD.Gameplay.UserInput
{
    /// <summary>
    /// El mapa de la arena, a pantalla completa. No hay minimapa: se abre con Tab en la PC y con
    /// el boton MAPA en el celular.
    /// </summary>
    /// <remarks>
    /// <para><b>La imagen</b> la saca una camara ortogonal desde arriba que solo esta prendida
    /// mientras el mapa esta abierto: lo que se ve es la arena de verdad, con las texturas que
    /// tenga, y no un dibujo que haya que mantener a mano. Los personajes quedan afuera de esa
    /// camara y se dibujan como marcas encima.</para>
    ///
    /// <para><b>Que se ve:</b> uno mismo (con la direccion para donde mira), los companeros de
    /// equipo, las zonas y las salidas, y en el futbol los arcos y la pelota. Los rivales no: el
    /// mapa es para ubicarse, no para cazar.</para>
    /// </remarks>
    public class ArenaMapUI : MonoBehaviour
    {
        const string k_Arena = "BossRoom";
        const int k_TextureSize = 1024;
        const float k_MapSide = 860f;

        static ArenaMapUI s_Instance;

        /// <summary>True con el mapa abierto.</summary>
        public static bool IsOpen => s_Instance != null && s_Instance.m_Open;

        /// <summary>Abre o cierra el mapa (lo usa el boton del celular).</summary>
        public static void Toggle()
        {
            if (s_Instance != null) s_Instance.SetOpen(!s_Instance.m_Open);
        }

        bool m_Open;
        GameObject m_Root;
        RectTransform m_Map;
        RawImage m_Image;
        RenderTexture m_Texture;
        Camera m_Camera;

        Vector3 m_Center;
        float m_HalfSide = 30f;
        string m_BoundsScene;

        RectTransform m_Self;
        readonly List<RectTransform> m_Mates = new List<RectTransform>();
        readonly List<RectTransform> m_Zones = new List<RectTransform>();
        RectTransform m_Ball;
        RectTransform m_GoalA;
        RectTransform m_GoalB;

        NetworkGameState m_GameState;
        float m_NextScan;
        readonly List<ServerCharacter> m_Characters = new List<ServerCharacter>();

        public static void Install()
        {
            if (s_Instance != null) return;
            var go = new GameObject(nameof(ArenaMapUI));
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<ArenaMapUI>();
        }

        void Awake()
        {
            Build();
            m_Root.SetActive(false);
        }

        void Build()
        {
            var canvasGo = new GameObject("Canvas");
            canvasGo.transform.SetParent(transform, false);
            UIKit.Root(canvasGo, "Mapa", 260);
            m_Root = canvasGo;

            // El velo es un Button (lo pone el kit): un click sobre el mapa no sale como ataque.
            UIKit.Scrim(canvasGo.transform, 0.78f);

            var card = UIKit.NewRect(canvasGo.transform, "Marco");
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(k_MapSide + 24f, k_MapSide + 96f);
            var frame = card.gameObject.AddComponent<Image>();
            frame.color = UIColors.Panel;
            UIKit.Outline(card.gameObject, UIColors.Oro);

            var title = UIKit.Text(card, "MAPA", UIKit.TextStyle.Title, TextAlignmentOptions.Left, UIColors.Crema);
            var titleRect = title.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = new Vector2(0f, -14f);
            titleRect.sizeDelta = new Vector2(-48f, 56f);

            var hint = UIKit.Text(card, Application.isMobilePlatform ? "" : "TAB PARA CERRAR", UIKit.TextStyle.Caption,
                TextAlignmentOptions.Right, UIColors.Crema);
            var hintRect = hint.rectTransform;
            hintRect.anchorMin = new Vector2(0f, 1f);
            hintRect.anchorMax = new Vector2(1f, 1f);
            hintRect.pivot = new Vector2(0.5f, 1f);
            hintRect.anchoredPosition = new Vector2(-70f, -24f);
            hintRect.sizeDelta = new Vector2(-48f, 40f);

            var close = UIKit.IconButton(card, UIIcons.Icon.Close, UIKit.Role.Secondary, () => SetOpen(false));
            var closeRect = close.GetComponent<RectTransform>();
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-12f, -12f);

            m_Map = UIKit.NewRect(card, "Imagen");
            m_Map.anchorMin = m_Map.anchorMax = m_Map.pivot = new Vector2(0.5f, 0f);
            m_Map.anchoredPosition = new Vector2(0f, 12f);
            m_Map.sizeDelta = new Vector2(k_MapSide, k_MapSide);
            m_Image = m_Map.gameObject.AddComponent<RawImage>();
            m_Image.raycastTarget = false;
            m_Image.color = Color.white;

            m_Self = Marker("Yo", UIColors.Oro, 30f, true);
        }

        void Update()
        {
            bool inArena = SceneManager.GetActiveScene().name == k_Arena && NetworkClient.active
                           && ClientInputSender.LocalInstance != null;
            if (!inArena)
            {
                if (m_Open) SetOpen(false);
                return;
            }

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame) SetOpen(!m_Open);
            if (!m_Open) return;

            if (PauseMenuUI.IsAnyOpen)
            {
                SetOpen(false);
                return;
            }

            Refresh();
        }

        void SetOpen(bool open)
        {
            if (open == m_Open) return;
            m_Open = open;
            m_Root.SetActive(open);

            if (open)
            {
                EnsureBounds();
                EnsureCamera();
                m_NextScan = 0f;
            }

            if (m_Camera != null) m_Camera.enabled = open;
        }

        // ── Lo que mira la camara ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Los limites de la arena: lo que ocupa el piso. Se mide una vez por escena; si no hay
        /// nada en la capa del piso, se usa todo lo que esta en la del escenario.
        /// </summary>
        void EnsureBounds()
        {
            var scene = SceneManager.GetActiveScene();
            string key = scene.name + scene.handle;
            if (m_BoundsScene == key) return;
            m_BoundsScene = key;

            bool any = false;
            var bounds = new Bounds();
            int ground = LayerMask.NameToLayer("Ground");
            foreach (var collider in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (collider.gameObject.layer != ground || collider.isTrigger) continue;
                if (!any) { bounds = collider.bounds; any = true; }
                else bounds.Encapsulate(collider.bounds);
            }

            if (!any)
            {
                int environment = LayerMask.NameToLayer("Environment");
                foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (renderer.gameObject.layer != environment) continue;
                    if (!any) { bounds = renderer.bounds; any = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
            }

            if (!any) bounds = new Bounds(Vector3.zero, new Vector3(60f, 4f, 60f));

            m_Center = bounds.center;
            // Un mapa cuadrado con un margen chico; la arena entra entera por su lado mas largo.
            m_HalfSide = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z) * 1.06f, 10f, 400f);
            m_TopY = bounds.max.y;
        }

        float m_TopY;

        void EnsureCamera()
        {
            if (m_Texture == null)
            {
                m_Texture = new RenderTexture(k_TextureSize, k_TextureSize, 16) { name = "Mapa" };
                m_Image.texture = m_Texture;
            }

            if (m_Camera == null)
            {
                var go = new GameObject("CamaraMapa");
                DontDestroyOnLoad(go);
                m_Camera = go.AddComponent<Camera>();
                m_Camera.orthographic = true;
                m_Camera.clearFlags = CameraClearFlags.SolidColor;
                m_Camera.backgroundColor = UIColors.Noche;
                m_Camera.targetTexture = m_Texture;
                m_Camera.enabled = false;
            }

            // Sin personajes ni monstruos (van como marcas) y sin UI.
            int mask = ~0;
            foreach (var layer in new[] { "PCs", "NPCs", "UI" })
            {
                int index = LayerMask.NameToLayer(layer);
                if (index >= 0) mask &= ~(1 << index);
            }

            m_Camera.cullingMask = mask;
            m_Camera.orthographicSize = m_HalfSide;
            m_Camera.nearClipPlane = 0.3f;
            m_Camera.farClipPlane = 400f;
            // Mirando para abajo, con el norte del mundo (+Z) arriba de la imagen.
            m_Camera.transform.SetPositionAndRotation(new Vector3(m_Center.x, m_TopY + 60f, m_Center.z),
                Quaternion.Euler(90f, 0f, 0f));
        }

        // ── Las marcas ────────────────────────────────────────────────────────────────────────

        void Refresh()
        {
            var me = ClientInputSender.LocalInstance.Character;
            if (m_GameState == null) m_GameState = FindAnyObjectByType<NetworkGameState>();

            if (me != null)
            {
                Place(m_Self, me.transform.position);
                // La flecha apunta para donde mira la camara: es la direccion de "adelante" al mover.
                float yaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : me.transform.eulerAngles.y;
                m_Self.localRotation = Quaternion.Euler(0f, 0f, -yaw);
                m_Self.SetAsLastSibling();
            }

            if (Time.unscaledTime >= m_NextScan)
            {
                m_NextScan = Time.unscaledTime + 0.25f;
                m_Characters.Clear();
                foreach (var player in FindObjectsByType<PlayerServerCharacter>(FindObjectsSortMode.None))
                {
                    var character = player.GetComponent<ServerCharacter>();
                    if (character != null) m_Characters.Add(character);
                }
            }

            // Companeros: solo en los modos por equipos, y solo los vivos.
            int mates = 0;
            if (me != null && m_GameState != null && m_GameState.IsTeamMode)
            {
                byte team = m_GameState.TeamOf(me);
                var color = ClubColors.At(m_GameState.ClubOfTeam(team)).Primary;
                foreach (var character in m_Characters)
                {
                    if (character == null || character == me) continue;
                    if (character.LifeState != LifeState.Alive) continue;
                    if (m_GameState.TeamOf(character) != team) continue;

                    while (m_Mates.Count <= mates) m_Mates.Add(Marker("Companero", color, 22f, false));
                    var mark = m_Mates[mates++];
                    mark.GetComponent<Image>().color = color;
                    mark.gameObject.SetActive(true);
                    Place(mark, character.transform.position);
                }
            }

            for (int i = mates; i < m_Mates.Count; i++) m_Mates[i].gameObject.SetActive(false);

            RefreshZones();
            RefreshFootball();
        }

        void RefreshZones()
        {
            int used = 0;
            if (m_GameState != null)
            {
                foreach (var zone in m_GameState.Zones)
                {
                    while (m_Zones.Count <= used) m_Zones.Add(Ring());
                    var ring = m_Zones[used++];
                    var color = ZoneRules.ColorFor(zone.Kind);
                    ring.GetComponent<Image>().color = new Color(color.r, color.g, color.b, 0.55f);
                    float side = zone.Radius * 2f / (m_HalfSide * 2f) * k_MapSide;
                    ring.sizeDelta = new Vector2(Mathf.Max(18f, side), Mathf.Max(18f, side));
                    ring.gameObject.SetActive(true);
                    Place(ring, zone.Position);
                    ring.SetAsFirstSibling();
                }
            }

            for (int i = used; i < m_Zones.Count; i++) m_Zones[i].gameObject.SetActive(false);
        }

        void RefreshFootball()
        {
            bool football = m_GameState != null && m_GameState.IsFootball;
            if (!football)
            {
                if (m_Ball != null) m_Ball.gameObject.SetActive(false);
                if (m_GoalA != null) m_GoalA.gameObject.SetActive(false);
                if (m_GoalB != null) m_GoalB.gameObject.SetActive(false);
                return;
            }

            if (m_Ball == null) m_Ball = Marker("Pelota", Color.white, 18f, false);
            if (m_GoalA == null) m_GoalA = Marker("ArcoA", Color.white, 34f, false);
            if (m_GoalB == null) m_GoalB = Marker("ArcoB", Color.white, 34f, false);

            m_GoalA.GetComponent<Image>().color = ClubColors.At(m_GameState.TeamClubA).Primary;
            m_GoalB.GetComponent<Image>().color = ClubColors.At(m_GameState.TeamClubB).Primary;
            m_Ball.gameObject.SetActive(true);
            m_GoalA.gameObject.SetActive(true);
            m_GoalB.gameObject.SetActive(true);
            Place(m_GoalA, m_GameState.GoalA);
            Place(m_GoalB, m_GameState.GoalB);
            Place(m_Ball, m_GameState.BallPosition);
            m_Ball.SetAsLastSibling();
        }

        /// <summary>Pone una marca donde cae <paramref name="world"/> sobre la imagen.</summary>
        void Place(RectTransform mark, Vector3 world)
        {
            float u = (world.x - m_Center.x) / (m_HalfSide * 2f);
            float v = (world.z - m_Center.z) / (m_HalfSide * 2f);
            mark.anchoredPosition = new Vector2(Mathf.Clamp(u, -0.5f, 0.5f) * k_MapSide,
                Mathf.Clamp(v, -0.5f, 0.5f) * k_MapSide);
        }

        /// <summary>Un punto con borde; con <paramref name="arrow"/>, una punta que dice para donde mira.</summary>
        RectTransform Marker(string name, Color color, float size, bool arrow)
        {
            var rect = UIKit.NewRect(m_Map, name);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(size, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = Circle();
            image.color = color;
            image.raycastTarget = false;
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = UIColors.Tinta;
            outline.effectDistance = new Vector2(2f, -2f);

            if (arrow)
            {
                var tip = UIKit.NewRect(rect, "Punta");
                tip.anchorMin = tip.anchorMax = new Vector2(0.5f, 0.5f);
                tip.pivot = new Vector2(0.5f, 0f);
                tip.anchoredPosition = new Vector2(0f, size * 0.35f);
                tip.sizeDelta = new Vector2(size * 0.32f, size * 0.75f);
                var tipImage = tip.gameObject.AddComponent<Image>();
                tipImage.color = color;
                tipImage.raycastTarget = false;
                var tipOutline = tip.gameObject.AddComponent<Outline>();
                tipOutline.effectColor = UIColors.Tinta;
                tipOutline.effectDistance = new Vector2(2f, -2f);
            }

            return rect;
        }

        RectTransform Ring()
        {
            var rect = UIKit.NewRect(m_Map, "Zona");
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = Circle();
            image.raycastTarget = false;
            return rect;
        }

        static Sprite s_Circle;

        static Sprite Circle()
        {
            if (s_Circle != null) return s_Circle;
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x + 0.5f - r, y + 0.5f - r).magnitude;
                byte a = (byte)(Mathf.Clamp01(r - d) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            s_Circle = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return s_Circle;
        }

        void OnDestroy()
        {
            if (m_Texture != null) m_Texture.Release();
        }
    }
}
