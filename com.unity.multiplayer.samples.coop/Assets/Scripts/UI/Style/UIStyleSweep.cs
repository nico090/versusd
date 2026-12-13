using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI.Style
{
    /// <summary>
    /// Pone el estilo elegido en todo lo que hay en pantalla, de todas las escenas: las letras
    /// pasan a Anton (titulos) y Barlow (el resto), y los iconos dibujados de <see cref="UIIcons"/>
    /// pasan a los glifos de Tabler. Llega tambien a los prefabs del sample, al HUD y a los
    /// textos del mundo (carteles, numeros de camiseta, nombres de sector), que no pasan por el kit.
    /// </summary>
    /// <remarks>
    /// <para>Barre cada medio segundo, como el restyler, porque la UI aparece tarde (la lista de
    /// salas, los popups, los asientos). Cada objeto se toca una vez.</para>
    ///
    /// <para>Cambiar la fuente de un TMP le cambia el material: se pierden el contorno y la
    /// sombra que le hubiera puesto alguien. Por eso se copian antes y se vuelven a poner.</para>
    /// </remarks>
    public class UIStyleSweep : MonoBehaviour
    {
        const float k_ScanSeconds = 0.5f;

        static UIStyleSweep s_Instance;

        readonly HashSet<int> m_Done = new HashSet<int>();
        float m_NextScan;

        static readonly int k_UnderlayColor = Shader.PropertyToID("_UnderlayColor");
        static readonly int k_UnderlayX = Shader.PropertyToID("_UnderlayOffsetX");
        static readonly int k_UnderlayY = Shader.PropertyToID("_UnderlayOffsetY");
        static readonly int k_UnderlaySoft = Shader.PropertyToID("_UnderlaySoftness");

        public static void Install()
        {
            if (s_Instance != null || Application.isBatchMode) return;
            var host = new GameObject(nameof(UIStyleSweep));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<UIStyleSweep>();
        }

        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Los ids se reciclan entre escenas: empezar de cero.
            m_Done.Clear();
            m_NextScan = 0f;
        }

        void LateUpdate()
        {
            if (Time.unscaledTime < m_NextScan) return;
            m_NextScan = Time.unscaledTime + k_ScanSeconds;
            if (UIFonts.Body == null) return;

            foreach (var text in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (text != null && m_Done.Add(text.GetInstanceID())) Restyle(text);
            }

            foreach (var image in FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (image == null || image.sprite == null || !m_Done.Add(image.GetInstanceID())) continue;
                if (UIIcons.TryIdentify(image.sprite, out _)) IconGlyph.Attach(image);
            }
        }

        // ── Letras ────────────────────────────────────────────────────────────────────────────

        static bool IsOurs(TMP_FontAsset font) =>
            font != null && (font == UIFonts.Display || font == UIFonts.Body || font == UIFonts.BodyStrong ||
                             font == UIFonts.Icons);

        static void Restyle(TMP_Text text)
        {
            if (IsOurs(text.font)) return;

            var font = Pick(text);
            if (font == null) return;

            // Contorno y sombra viven en el material de la fuente vieja: se guardan y se reponen.
            var old = text.fontSharedMaterial;
            float outlineWidth = text.outlineWidth;
            Color32 outlineColor = text.outlineColor;
            bool underlay = old != null && old.IsKeywordEnabled("UNDERLAY_ON");
            Color underlayColor = underlay && old.HasProperty(k_UnderlayColor) ? old.GetColor(k_UnderlayColor) : default;
            float ux = underlay && old.HasProperty(k_UnderlayX) ? old.GetFloat(k_UnderlayX) : 0f;
            float uy = underlay && old.HasProperty(k_UnderlayY) ? old.GetFloat(k_UnderlayY) : 0f;
            float us = underlay && old.HasProperty(k_UnderlaySoft) ? old.GetFloat(k_UnderlaySoft) : 0f;

            text.font = font;

            if (font == UIFonts.Display)
            {
                // Anton ya es negrita: el bold falso la empasta.
                text.fontStyle &= ~FontStyles.Bold;
                if (text.characterSpacing < 1f) text.characterSpacing = 1.5f;
            }

            if (outlineWidth > 0f || underlay)
            {
                var material = text.fontMaterial; // instancia propia
                if (outlineWidth > 0f)
                {
                    text.outlineWidth = outlineWidth;
                    text.outlineColor = outlineColor;
                }

                if (underlay)
                {
                    material.EnableKeyword("UNDERLAY_ON");
                    material.SetColor(k_UnderlayColor, underlayColor);
                    material.SetFloat(k_UnderlayX, ux);
                    material.SetFloat(k_UnderlayY, uy);
                    material.SetFloat(k_UnderlaySoft, us);
                }
            }
        }

        /// <summary>
        /// Anton para lo que es titulo (grande, o un texto del mundo: carteles, numeros), Barlow
        /// semibold para los botones, Barlow para el resto.
        /// </summary>
        static TMP_FontAsset Pick(TMP_Text text)
        {
            if (text is TextMeshPro) return UIFonts.Display;
            if (text.GetComponentInParent<TMP_InputField>(true) != null) return UIFonts.Body;
            float size = text.enableAutoSizing ? text.fontSizeMax : text.fontSize;
            if (size >= 44f) return UIFonts.Display;
            if (text.GetComponentInParent<Selectable>(true) != null) return UIFonts.BodyStrong;
            return UIFonts.Body;
        }
    }

    /// <summary>
    /// Muestra un icono de <see cref="UIIcons"/> con su glifo de Tabler: la imagen queda (el codigo
    /// que la usa le sigue cambiando color, sprite o visibilidad) pero invisible, y el glifo la copia.
    /// </summary>
    public class IconGlyph : MonoBehaviour
    {
        Image m_Image;
        TextMeshProUGUI m_Glyph;
        Sprite m_Shown;

        public static void Attach(Image image)
        {
            if (image.GetComponent<IconGlyph>() != null) return;
            image.gameObject.AddComponent<IconGlyph>().m_Image = image;
        }

        void Awake()
        {
            var go = new GameObject("Tabler", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var element = go.AddComponent<LayoutElement>();
            element.ignoreLayout = true;
            m_Glyph = go.AddComponent<TextMeshProUGUI>();
            m_Glyph.font = UIFonts.Icons;
            m_Glyph.alignment = TextAlignmentOptions.Center;
            m_Glyph.enableAutoSizing = true;
            m_Glyph.fontSizeMin = 8f;
            m_Glyph.fontSizeMax = 200f;
            m_Glyph.enableWordWrapping = false;
            m_Glyph.raycastTarget = false;
            m_Glyph.margin = Vector4.zero;
        }

        void LateUpdate()
        {
            if (m_Image == null) return;

            if (m_Image.sprite != m_Shown)
            {
                m_Shown = m_Image.sprite;
                m_Glyph.text = m_Shown != null && UIIcons.TryIdentify(m_Shown, out var icon) ? For(icon) : string.Empty;
            }

            // La imagen sigue mandando (color y si se ve); lo que se dibuja es el glifo.
            m_Image.canvasRenderer.SetAlpha(0f);
            m_Glyph.enabled = m_Image.enabled;
            m_Glyph.color = m_Image.color;
        }

        public static string For(UIIcons.Icon icon)
        {
            switch (icon)
            {
                case UIIcons.Icon.Play: return UIGlyphs.PlayerPlay;
                case UIIcons.Icon.Pause: return UIGlyphs.PlayerPause;
                case UIIcons.Icon.Gear: return UIGlyphs.Settings;
                case UIIcons.Icon.Close: return UIGlyphs.X;
                case UIIcons.Icon.Back: return UIGlyphs.ArrowBack;
                case UIIcons.Icon.Forward: return UIGlyphs.ChevronRight;
                case UIIcons.Icon.Refresh: return UIGlyphs.Refresh;
                case UIIcons.Icon.Plus: return UIGlyphs.Plus;
                case UIIcons.Icon.Search: return UIGlyphs.Search;
                case UIIcons.Icon.Lock: return UIGlyphs.Lock;
                case UIIcons.Icon.User: return UIGlyphs.User;
                case UIIcons.Icon.Users: return UIGlyphs.Users;
                case UIIcons.Icon.Globe: return UIGlyphs.World;
                case UIIcons.Icon.Key: return UIGlyphs.Key;
                case UIIcons.Icon.Sword: return UIGlyphs.Sword;
                case UIIcons.Icon.Swords: return UIGlyphs.Swords;
                case UIIcons.Icon.Shield: return UIGlyphs.Shield;
                case UIIcons.Icon.Skull: return UIGlyphs.Skull;
                case UIIcons.Icon.Trophy: return UIGlyphs.Trophy;
                case UIIcons.Icon.Crown: return UIGlyphs.Crown;
                case UIIcons.Icon.Clock: return UIGlyphs.Clock;
                case UIIcons.Icon.Heart: return UIGlyphs.Heart;
                case UIIcons.Icon.Check: return UIGlyphs.Check;
                case UIIcons.Icon.Warning: return UIGlyphs.AlertTriangle;
                case UIIcons.Icon.Signal: return UIGlyphs.AntennaBars5;
                case UIIcons.Icon.Exit: return UIGlyphs.Logout;
                case UIIcons.Icon.Speaker: return UIGlyphs.Volume;
                case UIIcons.Icon.Home: return UIGlyphs.Home;
                case UIIcons.Icon.Copy: return UIGlyphs.Copy;
                case UIIcons.Icon.Dice: return UIGlyphs.Dice5;
                case UIIcons.Icon.Bolt: return UIGlyphs.Bolt;
                case UIIcons.Icon.Flag: return UIGlyphs.Flag;
                default: return string.Empty;
            }
        }
    }
}
