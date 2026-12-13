using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VersusD.Gameplay.UI.Style
{
    /// <summary>
    /// El zocalo "EN VIVO": rotulo rojo a la izquierda y una tira de texto que corre de derecha a
    /// izquierda y vuelve a entrar. Se cuelga de un rect que ocupa el ancho de la pantalla.
    /// </summary>
    public class TvTicker : MonoBehaviour
    {
        const float k_Speed = 110f;

        RectTransform m_Crawl;
        TextMeshProUGUI m_Text;
        float m_Width;

        /// <summary>Arma el zocalo en el borde de abajo de <paramref name="parent"/>.</summary>
        public static TvTicker Build(RectTransform parent, float height, string text)
        {
            var strip = TvGraphics.New(parent, "Zocalo");
            strip.anchorMin = new Vector2(0f, 0f);
            strip.anchorMax = new Vector2(1f, 0f);
            strip.pivot = new Vector2(0.5f, 0f);
            strip.sizeDelta = new Vector2(0f, height);
            var stripImage = strip.gameObject.AddComponent<Image>();
            stripImage.color = UIColors.Tinta;
            stripImage.raycastTarget = false;

            float tagWidth = height * 3.3f;
            var tag = TvGraphics.New(strip, "EnVivo");
            tag.anchorMin = new Vector2(0f, 0f);
            tag.anchorMax = new Vector2(0f, 1f);
            tag.pivot = new Vector2(0f, 0.5f);
            tag.sizeDelta = new Vector2(tagWidth, 0f);
            var tagImage = tag.gameObject.AddComponent<Image>();
            tagImage.color = UIColors.RojoFilete;
            tagImage.raycastTarget = false;
            var tagText = TvGraphics.Label(tag, "Texto", "EN VIVO", height * 0.44f, UIColors.Crema, display: true);
            UIKit.Stretch(tagText.rectTransform);

            var window = TvGraphics.New(strip, "Ventana");
            window.anchorMin = Vector2.zero;
            window.anchorMax = Vector2.one;
            window.offsetMin = new Vector2(tagWidth, 0f);
            window.offsetMax = Vector2.zero;
            window.gameObject.AddComponent<RectMask2D>();

            var ticker = strip.gameObject.AddComponent<TvTicker>();
            ticker.m_Crawl = TvGraphics.New(window, "Tira");
            ticker.m_Crawl.anchorMin = new Vector2(0f, 0f);
            ticker.m_Crawl.anchorMax = new Vector2(0f, 1f);
            ticker.m_Crawl.pivot = new Vector2(0f, 0.5f);
            ticker.m_Text = TvGraphics.Label(ticker.m_Crawl, "Texto", text, height * 0.38f,
                new Color(UIColors.Crema.r, UIColors.Crema.g, UIColors.Crema.b, 0.88f), display: false,
                TextAlignmentOptions.Left);
            UIKit.Stretch(ticker.m_Text.rectTransform);
            ticker.m_Crawl.anchoredPosition = new Vector2(36f, 0f);
            return ticker;
        }

        void Update()
        {
            if (m_Crawl == null) return;
            if (m_Width <= 0f)
            {
                m_Width = m_Text.preferredWidth;
                m_Crawl.sizeDelta = new Vector2(m_Width, 0f);
                return;
            }

            var p = m_Crawl.anchoredPosition;
            p.x -= k_Speed * Time.unscaledDeltaTime;
            if (p.x < -m_Width) p.x = ((RectTransform)m_Crawl.parent).rect.width;
            m_Crawl.anchoredPosition = p;
        }
    }
}
