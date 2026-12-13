using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI.Style
{
    /// <summary>
    /// El icono de cada poder, por su nombre original (el <c>DisplayedName</c> del asset, el mismo
    /// que usa <c>FootballNames</c>): lo que se ve en el boton dice el arma que se usa.
    /// </summary>
    /// <remarks>
    /// Los iconos del asset (<c>Config.Icon</c>) son los dibujos del sample, de espadas y rayos.
    /// Este mapa los reemplaza en runtime sin tocar ningun asset; un poder que no este aca sigue
    /// mostrando su sprite, asi que un poder nuevo nunca queda con el boton vacio.
    /// </remarks>
    public static class UIPowerIcons
    {
        static readonly Dictionary<string, string> s_Icons = new Dictionary<string, string>
        {
            // El Caudillo: palo y bombo.
            { "Battle Hammer", UIGlyphs.Hammer },        // Palazo
            { "Shield Aura", UIGlyphs.Wall },            // Pared
            { "Tank Rush", UIGlyphs.Run },               // Barrida
            { "Frost Nova", UIGlyphs.Hourglass },        // Hacer tiempo

            // El Chucky: piedras.
            { "Ranged Shot", UIGlyphs.Meteor },          // Piedrazo
            { "Charged Shot", UIGlyphs.TargetArrow },    // Cascotazo
            { "Volley", UIGlyphs.CloudRain },            // Lluvia de piedras

            // El Turro: molotovs.
            { "Magic Bolt", UIGlyphs.Bottle },           // Molotov
            { "Healing Touch", UIGlyphs.Droplet },       // Aguita del masajista
            { "Meteor", UIGlyphs.Flame },                // La grande

            // El Gacho: la faca.
            { "Shiv", UIGlyphs.Slice },                  // Puntazo
            { "Dashing Strike", UIGlyphs.BallFootball }, // Gambeta
            { "Sneak", UIGlyphs.Ghost },                 // Desaparecer del partido
            { "Twisting Slash", UIGlyphs.Tornado },      // Bicicleta

            // Comunes.
            { "Pick Up", UIGlyphs.HandGrab },
            { "Drop", UIGlyphs.HandStop },
            { "Revive", UIGlyphs.MedicalCross },
        };

        const string k_GlyphName = "Glifo";

        /// <summary>
        /// Dibuja el poder en <paramref name="image"/>: un panel redondeado de la paleta con el
        /// icono encima, en lugar del dibujo del sample. Devuelve false (y deja el sprite del
        /// asset) si el poder no tiene icono, asi un poder nuevo nunca queda vacio. Lo usan la
        /// barra de la partida y la seleccion de personaje, para que se vean igual.
        /// </summary>
        public static bool Apply(Image image, string displayedName, Sprite fallback)
        {
            var glyph = For(displayedName);
            if (glyph == null)
            {
                Hide(image);
                image.sprite = fallback;
                return fallback != null;
            }

            image.sprite = HudSkin.PanelSprite;
            image.type = Image.Type.Sliced;
            image.preserveAspect = false;
            image.color = UIColors.Panel;

            var existing = image.transform.Find(k_GlyphName);
            TextMeshProUGUI text;
            if (existing != null)
            {
                text = existing.GetComponent<TextMeshProUGUI>();
                existing.gameObject.SetActive(true);
            }
            else
            {
                var go = new GameObject(k_GlyphName, typeof(RectTransform));
                var rect = (RectTransform)go.transform;
                rect.SetParent(image.transform, false);
                // Primero entre los hijos: la recarga y el resaltado del boton lo siguen tapando.
                rect.SetAsFirstSibling();
                rect.anchorMin = new Vector2(0.17f, 0.17f);
                rect.anchorMax = new Vector2(0.83f, 0.83f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;

                text = go.AddComponent<TextMeshProUGUI>();
                text.raycastTarget = false;
                text.alignment = TextAlignmentOptions.Center;
                text.enableWordWrapping = false;
                text.overflowMode = TextOverflowModes.Overflow;
                text.enableAutoSizing = true;
                text.fontSizeMin = 8f;
                text.fontSizeMax = 200f;
                text.color = UIColors.Crema;
                if (UIFonts.Icons != null) text.font = UIFonts.Icons;
            }

            text.text = glyph;
            return true;
        }

        /// <summary>Vuelve al sprite del asset: saca el icono y el tinte del panel.</summary>
        public static void Hide(Image image)
        {
            var existing = image.transform.Find(k_GlyphName);
            if (existing != null) existing.gameObject.SetActive(false);
            image.color = Color.white;
            image.type = Image.Type.Simple;
        }

        /// <summary>El icono del poder, o null si no tiene uno asignado.</summary>
        public static string For(string displayedName)
        {
            if (string.IsNullOrEmpty(displayedName)) return null;
            return s_Icons.TryGetValue(displayedName.Trim(), out var glyph) ? glyph : null;
        }
    }
}
