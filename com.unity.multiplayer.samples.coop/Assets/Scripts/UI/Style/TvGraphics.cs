using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI.Style
{
    /// <summary>
    /// Las piezas de la grafica de transmision (direccion A de la UI): placas planas o inclinadas
    /// que se encadenan en fila, como el marcador de un partido por TV, y rotulos en Anton o
    /// Barlow encima. Todo se arma con layout groups, asi que cada placa mide lo que su texto.
    /// </summary>
    public static class TvGraphics
    {
        /// <summary>Una fila horizontal que se ajusta a su contenido, sin espacio entre placas.</summary>
        /// <param name="fit">
        /// Falso cuando la fila va dentro de otro layout group: ese ya la mide, y dos que la miden
        /// se pelean (Unity lo avisa con un warning).
        /// </param>
        public static RectTransform Row(Transform parent, string name, float spacing = 0f,
            TextAnchor alignment = TextAnchor.MiddleCenter, bool fit = true)
        {
            var rect = New(parent, name);
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = alignment;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            if (fit) Fit(rect);
            return rect;
        }

        /// <summary>Una columna que se ajusta a su contenido.</summary>
        public static RectTransform Column(Transform parent, string name, float spacing, TextAnchor alignment,
            bool fit = true)
        {
            var rect = New(parent, name);
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = alignment;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            if (fit) Fit(rect);
            return rect;
        }

        /// <summary>
        /// Una placa de color con relleno, que mide lo que su contenido. Inclinada usa el sprite
        /// de boton de <see cref="ToonMenuSkin"/>; derecha, un rectangulo liso.
        /// </summary>
        public static Image Plate(Transform parent, string name, Color color, bool skew,
            Vector2 padding, float spacing = 8f)
        {
            var rect = New(parent, name);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (skew)
            {
                image.sprite = ToonMenuSkin.ButtonFillSprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 1.6f;
            }

            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            int px = Mathf.RoundToInt(padding.x + (skew ? 8f : 0f));
            int py = Mathf.RoundToInt(padding.y);
            layout.padding = new RectOffset(px, px, py, py);
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return image;
        }

        /// <summary>Un rotulo: Anton (display) para cifras y titulos, Barlow para lo demas.</summary>
        public static TextMeshProUGUI Label(Transform parent, string name, string text, float size,
            Color color, bool display, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var rect = New(parent, name);
            var tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = display ? UIFonts.Display : UIFonts.BodyStrong;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.enableWordWrapping = false;
            tmp.raycastTarget = false;
            tmp.characterSpacing = display ? 2f : 1f;
            return tmp;
        }

        /// <summary>Una franja de color fija, para el filo de un cartel (la barra celeste del costado).</summary>
        public static Image Bar(Transform parent, string name, Color color, float width)
        {
            var rect = New(parent, name);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.minWidth = width;
            element.preferredWidth = width;
            element.flexibleHeight = 1f;
            return image;
        }

        /// <summary>Negro o crema, el que se lea sobre <paramref name="background"/>.</summary>
        public static Color InkFor(Color background)
        {
            float luminance = 0.2126f * background.r + 0.7152f * background.g + 0.0722f * background.b;
            return luminance > 0.5f ? UIColors.Tinta : UIColors.Crema;
        }

        public static RectTransform New(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        static void Fit(RectTransform rect)
        {
            var fitter = rect.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        /// <summary>Ancla un rect a una esquina o borde de la pantalla, con su pivot en el mismo lugar.</summary>
        public static void Pin(RectTransform rect, Vector2 anchor, Vector2 offset)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = offset;
        }

        // ── Pantallas enteras ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// Un canvas de pantalla completa con su area segura, escalado a la resolucion de
        /// referencia. <paramref name="sortingOrder"/>: las pantallas propias van en 120.
        /// </summary>
        public static RectTransform Screen(GameObject host, string name, int sortingOrder, out Canvas canvas)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(host.transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = UIKit.ReferenceResolution;
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            UIKit.EnsureEventSystem();
            return (RectTransform)go.transform;
        }

        /// <summary>El fondo de la transmision: Noche liso con rayas diagonales apenas marcadas.</summary>
        public static void Backdrop(Transform parent)
        {
            var back = New(parent, "Fondo");
            UIKit.Stretch(back);
            var image = back.gameObject.AddComponent<Image>();
            image.color = UIColors.Noche;

            var stripes = New(back, "Rayas");
            UIKit.Stretch(stripes);
            var stripesImage = stripes.gameObject.AddComponent<Image>();
            stripesImage.sprite = Stripes();
            stripesImage.type = Image.Type.Tiled;
            stripesImage.color = new Color(1f, 1f, 1f, 0.03f);
            stripesImage.raycastTarget = false;
        }

        static Sprite s_Stripes;

        /// <summary>Un tile de 128 px con una banda diagonal: repetido, rayas inclinadas sin costura.</summary>
        public static Sprite Stripes()
        {
            if (s_Stripes != null) return s_Stripes;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Transmision_Rayas",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float t = Mathf.Repeat(x + y, size) / size;
                    float alpha = Mathf.Clamp01((0.5f - Mathf.Abs(t - 0.25f) * 2f) * 40f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            s_Stripes = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return s_Stripes;
        }

        // ── Botones ───────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Un boton de la transmision: placa inclinada (o derecha) del color dado, con un icono de
        /// Tabler y el rotulo. Se aclara al pasar el mouse y se oscurece al apretar.
        /// </summary>
        public static Button Button(Transform parent, string name, string label, string glyph, Color fill,
            float height, float fontSize, UnityAction onClick, bool skew = true, bool display = false,
            float width = -1f, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var rect = New(parent, name);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;
            if (skew)
            {
                image.sprite = ToonMenuSkin.ButtonFillSprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 1.2f;
            }

            var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = image;
            button.colors = new ColorBlock
            {
                normalColor = fill,
                highlightedColor = Color.Lerp(fill, Color.white, 0.18f),
                pressedColor = Color.Lerp(fill, Color.black, 0.25f),
                selectedColor = fill,
                disabledColor = new Color(fill.r * 0.5f, fill.g * 0.5f, fill.b * 0.5f, 0.6f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f,
            };
            if (onClick != null) button.onClick.AddListener(onClick);

            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            int pad = Mathf.RoundToInt(height * 0.38f);
            layout.padding = new RectOffset(pad, pad, 0, 0);
            layout.spacing = height * 0.22f;
            layout.childAlignment = alignment;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.minHeight = height;
            element.preferredHeight = height;
            if (width > 0f)
            {
                element.minWidth = width;
                element.preferredWidth = width;
            }

            var ink = InkFor(fill.a < 0.1f ? UIColors.Noche : fill);
            if (!string.IsNullOrEmpty(glyph))
            {
                var icon = Label(rect, "Icono", glyph, fontSize * 1.05f, ink, display: false);
                icon.font = UIFonts.Icons;
            }

            if (!string.IsNullOrEmpty(label))
            {
                Label(rect, "Rotulo", label, fontSize, ink, display, TextAlignmentOptions.Left);
            }

            return button;
        }

        /// <summary>El rotulo de un boton armado con <see cref="Button"/>.</summary>
        public static TextMeshProUGUI LabelOf(Component button)
        {
            var t = button.transform.Find("Rotulo");
            return t != null ? t.GetComponent<TextMeshProUGUI>() : null;
        }

        /// <summary>
        /// Un contorno de color alrededor de un rect (la seleccion): cuatro filos que no reciben
        /// clicks y no entran en el layout.
        /// </summary>
        public static GameObject Frame(RectTransform target, Color color, float thickness)
        {
            var root = New(target, "Marco");
            UIKit.Stretch(root);
            root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            void Edge(Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
            {
                var e = New(root, "Filo");
                e.anchorMin = min;
                e.anchorMax = max;
                e.offsetMin = offMin;
                e.offsetMax = offMax;
                var img = e.gameObject.AddComponent<Image>();
                img.color = color;
                img.raycastTarget = false;
            }

            Edge(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero);
            Edge(new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness));
            Edge(new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f));
            Edge(new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-thickness, 0f), Vector2.zero);
            return root.gameObject;
        }

        /// <summary>Fija el tamano de un hijo de layout.</summary>
        public static LayoutElement Size(Component c, float width = -1f, float height = -1f, float flexibleWidth = -1f)
        {
            var element = c.GetComponent<LayoutElement>();
            if (element == null) element = c.gameObject.AddComponent<LayoutElement>();
            if (width > 0f) { element.minWidth = width; element.preferredWidth = width; }
            if (height > 0f) { element.minHeight = height; element.preferredHeight = height; }
            if (flexibleWidth >= 0f) element.flexibleWidth = flexibleWidth;
            return element;
        }
    }
}
