using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// The game's wordmark, drawn from type rather than from an image, and the one place its
    /// name and tagline are spelled.
    /// </summary>
    /// <remarks>
    /// <para><b>Why it exists.</b> The menus still showed the original sample's logo — a game
    /// called Boss Room — on the title screen of a game called VersusD. A wordmark is the one
    /// piece of art a game cannot borrow, so this draws its own.</para>
    ///
    /// <para><b>Why type and not a bitmap.</b> A drawn logo would be an imported asset wired into
    /// a prefab, which is the arrangement this project has repeatedly lost to the Editor's asset
    /// cache. Set heavy, tracked out, contoured and lit from behind, type reads as a logo at
    /// title size, and it stays sharp at any resolution the game runs at.</para>
    ///
    /// <para><b>Colores.</b> Salen de docs/ARTE.md: una chapa Azul Boca redondeada, la palabra en
    /// Oro y la D en Crema. Sin resplandor ni contorno grueso: el logo se despega del fondo con
    /// la sombra sólida, como el resto de las placas.</para>
    /// </remarks>
    public static class BrandMark
    {
        /// <summary>The game's name, split where the accent colour takes over.</summary>
        public const string NameStem = "VERSUS";

        /// <summary>The tail of the name, drawn in <see cref="MarkViolet"/>.</summary>
        public const string NameAccent = "D";

        /// <summary>Sits under the mark wherever there is room for it.</summary>
        public const string Tagline = "PELEA DE BARRAS · EN VIVO DESDE EL BARRIO";

        /// <summary>
        /// El segundo color del logo, el de la D. El nombre quedó de cuando era violeta; hoy es
        /// Crema (#F4E9D2).
        /// </summary>
        public static readonly Color MarkViolet = new Color(0.957f, 0.914f, 0.824f, 1f);

        /// <summary>
        /// Builds the wordmark as a child of <paramref name="parent"/>, stretched over it. The
        /// caller owns the rect, so the mark inherits whatever anchoring the layout already had —
        /// which is what lets it stand in for an existing logo image without moving anything.
        /// </summary>
        /// <param name="withTagline">
        /// False in tight spots (a corner watermark), where a second line would only be noise.
        /// </param>
        public static RectTransform Build(RectTransform parent, bool withTagline = true)
        {
            var root = UIKit.NewRect(parent, "BrandMark");
            UIKit.Stretch(root);
            UIKit.Mark(root.gameObject);

            // La chapa detras de la palabra: anclada y no medida, porque el logo suele armarse
            // dentro de un rect que un layout todavia no midio (parent.rect sigue en cero).
            var plate = UIKit.NewRect(root, "Plate");
            plate.anchorMin = new Vector2(0.02f, 0.14f);
            plate.anchorMax = new Vector2(0.98f, 0.82f);
            plate.offsetMin = Vector2.zero;
            plate.offsetMax = Vector2.zero;
            // Transmision: sin chapa torcida; el logo va derecho sobre el fondo, como una placa de TV.

            var plateImage = plate.gameObject.AddComponent<Image>();
            plateImage.sprite = ToonMenuSkin.CardFillSprite;
            plateImage.type = Image.Type.Sliced;
            plateImage.color = Color.clear;
            plateImage.raycastTarget = false;

            var column = UIKit.Column(root, "Type", UIKit.Unit * 0.5f, 0f, TextAnchor.MiddleCenter);
            UIKit.Stretch(column);

            var name = UIKit.Text(column, Wordmark(), UIKit.TextStyle.Display, TextAlignmentOptions.Center,
                MarkViolet);
            name.enableWordWrapping = false;
            name.characterSpacing = 12f;
            name.outlineColor = ToonMenuSkin.Ink;

            // Auto-sizing is what makes one builder serve a full title plate and a small header:
            // the type fills whatever rect the caller happened to have.
            name.enableAutoSizing = true;
            name.fontSizeMin = 24f;
            name.fontSizeMax = 140f;

            var nameElement = name.GetComponent<LayoutElement>();
            nameElement.preferredHeight = -1f;
            nameElement.flexibleHeight = 1f;

            // A hard offset shadow, the same trick the menu plates use, so the mark reads as a
            // cut-out sitting above the scene behind it.
            var shadow = name.gameObject.AddComponent<Shadow>();
            shadow.effectColor = ToonMenuSkin.Ink;
            shadow.effectDistance = new Vector2(0f, -7f);
            // Contorno fino: separa la letra de la chapa sin volverse un trazo de historieta.
            name.outlineWidth = 0.12f;
            // Inclinada como las placas: la letra corrida, no el bloque rotado.
            name.fontStyle |= FontStyles.Italic;

            if (withTagline)
            {
                var rule = UIKit.Divider(column);
                var ruleRect = (RectTransform)rule.transform;
                ruleRect.sizeDelta = new Vector2(0f, 2f);

                var tagline = UIKit.Text(column, Tagline, UIKit.TextStyle.Caption, TextAlignmentOptions.Center,
                    HudSkin.Lapis);
                tagline.characterSpacing = 6f;
                tagline.enableWordWrapping = false;
                tagline.GetComponent<LayoutElement>().preferredHeight = 22f;
            }

            return root;
        }

        /// <summary>The name with its accent tail already coloured, for use in any TMP field.</summary>
        public static string Wordmark()
        {
            // Transmision: la D en oro, la marca de la casa.
            return NameStem + " <color=#" + ColorUtility.ToHtmlStringRGB(HudSkin.Gold) + ">" + NameAccent + "</color>";
        }
    }
}
