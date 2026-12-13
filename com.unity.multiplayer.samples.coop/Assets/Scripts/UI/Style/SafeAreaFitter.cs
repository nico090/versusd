using UnityEngine;

namespace VersusD.Gameplay.UI.Style
{
    /// <summary>
    /// Ajusta un rect al area segura de la pantalla: en un celular con muesca o con la barra de
    /// gestos, nada importante queda debajo. En PC el area segura es la pantalla entera y no hace
    /// nada.
    /// </summary>
    /// <remarks>
    /// Se recalcula cuando cambia el area o la resolucion (girar el telefono, cambiar el tamano de
    /// la ventana), no en cada cuadro.
    /// </remarks>
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaFitter : MonoBehaviour
    {
        Rect m_Applied;
        Vector2Int m_Resolution;

        /// <summary>Un hijo de <paramref name="parent"/> estirado sobre el area segura.</summary>
        public static RectTransform Create(Transform parent, string name = "AreaSegura")
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            go.AddComponent<SafeAreaFitter>().Apply();
            return rect;
        }

        void Update()
        {
            if (Screen.safeArea != m_Applied || Screen.width != m_Resolution.x || Screen.height != m_Resolution.y)
            {
                Apply();
            }
        }

        void Apply()
        {
            m_Applied = Screen.safeArea;
            m_Resolution = new Vector2Int(Screen.width, Screen.height);
            if (Screen.width <= 0 || Screen.height <= 0) return;

            var rect = (RectTransform)transform;
            rect.anchorMin = new Vector2(m_Applied.xMin / Screen.width, m_Applied.yMin / Screen.height);
            rect.anchorMax = new Vector2(m_Applied.xMax / Screen.width, m_Applied.yMax / Screen.height);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// Si la pantalla es de telefono (chica o tactil y apaisada angosta). Las pantallas lo usan
        /// para agrandar los botones: un dedo no es un mouse.
        /// </summary>
        public static bool IsHandheld =>
            Application.isMobilePlatform || (Input.touchSupported && Screen.dpi > 0f && Screen.height / Screen.dpi < 4.5f);
    }
}
