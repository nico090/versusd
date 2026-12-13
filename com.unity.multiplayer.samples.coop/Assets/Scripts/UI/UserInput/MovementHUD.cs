using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.UI;
using VersusD.Gameplay.UI.Style;

namespace VersusD.Gameplay.UserInput
{
    /// <summary>
    /// La HUD del movimiento: la mira del centro (solo con la camara al hombro), la barra de
    /// aguante (solo cuando no esta llena), el arma de fuego con su municion (solo extraccion) y,
    /// en el celular, los botones de saltar, de mapa y de disparar.
    /// </summary>
    /// <remarks>
    /// Se arma sola por codigo, como los controles tactiles: nada que un re-import de un prefab
    /// pueda borrar. Fuera de la arena queda apagada.
    /// </remarks>
    public class MovementHUD : MonoBehaviour
    {
        const string k_Arena = "BossRoom";

        static MovementHUD s_Instance;

        GameObject m_Root;
        GameObject m_Crosshair;
        GameObject m_StaminaGroup;
        Image m_StaminaFill;
        CanvasGroup m_StaminaFade;
        GameObject m_MobileButtons;
        bool m_IsTouch;

        readonly System.Collections.Generic.List<Image> m_CrossTicks = new System.Collections.Generic.List<Image>();
        RectTransform m_HitMarker;
        readonly System.Collections.Generic.List<Image> m_HitTicks = new System.Collections.Generic.List<Image>();
        float m_HitUntil;
        float m_HitDuration = k_HitMarkerSeconds;
        bool m_HitLethal;
        GameplayObjects.Character.ServerCharacter m_HitSource;

        /// <summary>Cuanto dura la marca de impacto en la mira.</summary>
        const float k_HitMarkerSeconds = 0.18f;

        // El nombre de lo que se puso en la mano, un momento bajo la mira al cambiar.
        TextMeshProUGUI m_SlotName;
        CanvasGroup m_SlotNameFade;
        float m_SlotNameUntil;
        Image m_WeaponBack;
        Outline m_WeaponInHand;

        GameObject m_WeaponPanel;
        TextMeshProUGUI m_WeaponName;
        TextMeshProUGUI m_WeaponAmmo;
        Button m_FireButton;
        TextMeshProUGUI m_FireLabel;

        public static void Install()
        {
            if (s_Instance != null) return;
            var go = new GameObject(nameof(MovementHUD));
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<MovementHUD>();
        }

        void Awake()
        {
            // Misma regla que el joystick: fuera de una plataforma movil, un mouse quiere decir PC.
            m_IsTouch = Application.isMobilePlatform || (Touchscreen.current != null && Mouse.current == null);
            Build();
            m_Root.SetActive(false);
        }

        void Build()
        {
            var canvasGo = new GameObject("Canvas");
            canvasGo.transform.SetParent(transform, false);
            UIKit.Root(canvasGo, "MovementHUD", 150);
            m_Root = canvasGo;
            var screen = UIKit.Screen(canvasGo.transform, "Pantalla");

            // ── La mira: cuatro rayitas y un punto, en crema con borde de tinta ──
            var cross = UIKit.NewRect(screen, "Mira");
            Center(cross, Vector2.zero, new Vector2(48f, 48f));
            Tick(cross, new Vector2(0f, 13f), new Vector2(4f, 12f));
            Tick(cross, new Vector2(0f, -13f), new Vector2(4f, 12f));
            Tick(cross, new Vector2(13f, 0f), new Vector2(12f, 4f));
            Tick(cross, new Vector2(-13f, 0f), new Vector2(12f, 4f));
            Tick(cross, Vector2.zero, new Vector2(4f, 4f));
            m_CrossTicks.AddRange(cross.GetComponentsInChildren<Image>());
            m_Crosshair = cross.gameObject;

            // ── La marca de impacto: una X alrededor de la mira, cuando un golpe propio entra ──
            m_HitMarker = UIKit.NewRect(cross, "Impacto");
            Center(m_HitMarker, Vector2.zero, new Vector2(48f, 48f));
            foreach (var corner in new[] { new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f) })
            {
                Tick(m_HitMarker, corner * 15f, new Vector2(4f, 13f));
                var tick = m_HitMarker.GetChild(m_HitMarker.childCount - 1);
                tick.localRotation = Quaternion.Euler(0f, 0f, corner.x * corner.y > 0f ? -45f : 45f);
            }

            m_HitTicks.AddRange(m_HitMarker.GetComponentsInChildren<Image>());
            m_HitMarker.gameObject.SetActive(false);

            // ── El aguante: una barrita bajo el centro, que se ve solo mientras se gasta ──
            var stamina = UIKit.NewRect(screen, "Aguante");
            Center(stamina, new Vector2(0f, -150f), new Vector2(220f, 12f));
            m_StaminaFade = stamina.gameObject.AddComponent<CanvasGroup>();
            m_StaminaFade.blocksRaycasts = false;
            var back = stamina.gameObject.AddComponent<Image>();
            back.color = new Color(UIColors.Tinta.r, UIColors.Tinta.g, UIColors.Tinta.b, 0.7f);
            back.raycastTarget = false;
            var fill = UIKit.NewRect(stamina, "Lleno");
            UIKit.Stretch(fill, 2f);
            m_StaminaFill = fill.gameObject.AddComponent<Image>();
            m_StaminaFill.color = UIColors.Oro;
            m_StaminaFill.raycastTarget = false;
            m_StaminaFill.type = Image.Type.Filled;
            m_StaminaFill.fillMethod = Image.FillMethod.Horizontal;
            m_StaminaFill.sprite = WhiteSprite();
            m_StaminaGroup = stamina.gameObject;

            // ── El arma: nombre, balas y la tecla, abajo a la derecha ──
            var weapon = UIKit.NewRect(screen, "Arma");
            Corner(weapon, new Vector2(1f, 0f), m_IsTouch ? new Vector2(-330f, 200f) : new Vector2(-190f, 90f));
            weapon.sizeDelta = new Vector2(300f, 96f);
            var weaponBack = weapon.gameObject.AddComponent<Image>();
            weaponBack.color = new Color(UIColors.Tinta.r, UIColors.Tinta.g, UIColors.Tinta.b, 0.75f);
            weaponBack.raycastTarget = false;
            m_WeaponBack = weaponBack;
            // Borde dorado cuando el arma es lo que esta en la mano.
            m_WeaponInHand = weapon.gameObject.AddComponent<Outline>();
            m_WeaponInHand.effectColor = UIColors.Oro;
            m_WeaponInHand.effectDistance = new Vector2(4f, -4f);
            m_WeaponInHand.enabled = false;
            var column = UIKit.Column(weapon, "Texto", 0f, UIKit.Unit, TextAnchor.MiddleCenter);
            UIKit.Stretch(column);
            m_WeaponName = UIKit.Text(column, string.Empty, UIKit.TextStyle.Label, TextAlignmentOptions.Center, UIColors.Crema);
            m_WeaponAmmo = UIKit.Text(column, string.Empty, UIKit.TextStyle.Heading, TextAlignmentOptions.Center, UIColors.Oro);
            foreach (var text in weapon.GetComponentsInChildren<TextMeshProUGUI>()) text.raycastTarget = false;
            m_WeaponPanel = weapon.gameObject;
            m_WeaponPanel.SetActive(false);

            // ── Lo que se puso en la mano, bajo la mira ──
            var slotName = UIKit.NewRect(screen, "EnLaMano");
            Center(slotName, new Vector2(0f, -110f), new Vector2(520f, 48f));
            m_SlotNameFade = slotName.gameObject.AddComponent<CanvasGroup>();
            m_SlotNameFade.blocksRaycasts = false;
            m_SlotNameFade.alpha = 0f;
            m_SlotName = UIKit.Text(slotName, string.Empty, UIKit.TextStyle.Heading, TextAlignmentOptions.Center, UIColors.Oro);
            UIKit.Stretch(m_SlotName.rectTransform);
            m_SlotName.raycastTarget = false;
            ClientInputSender.SlotChanged += OnSlotChanged;

            // ── Celular: saltar y abrir el mapa ──
            if (m_IsTouch)
            {
                var buttons = UIKit.NewRect(screen, "Botones");
                UIKit.Stretch(buttons);
                m_MobileButtons = buttons.gameObject;

                var jump = UIKit.Button(buttons, "SALTAR", UIKit.Role.Secondary,
                    () => ClientInputSender.MobileJumpPressed = true, width: 150f, height: 150f);
                Corner(jump.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(-120f, 470f));

                var map = UIKit.Button(buttons, "MAPA", UIKit.Role.Secondary, ArenaMapUI.Toggle,
                    UIIcons.Icon.Flag, width: 170f, height: 72f);
                Corner(map.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(-130f, -200f));

                m_FireButton = UIKit.Button(buttons, "FIERRO", UIKit.Role.Primary,
                    () => ClientInputSender.MobileFirePressed = true, width: 150f, height: 150f);
                Corner(m_FireButton.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(-120f, 650f));
                m_FireLabel = m_FireButton.GetComponentInChildren<TextMeshProUGUI>();
                m_FireButton.gameObject.SetActive(false);
            }
        }

        void Update()
        {
            bool inArena = SceneManager.GetActiveScene().name == k_Arena && NetworkClient.active;
            var input = ClientInputSender.LocalInstance;
            bool show = inArena && input != null && input.Character != null;
            if (m_Root.activeSelf != show) m_Root.SetActive(show);
            if (!show) return;

            bool mapOpen = ArenaMapUI.IsOpen;
            m_Crosshair.SetActive(ShoulderCamera.Active && !mapOpen);
            UpdateCrosshair(input);
            UpdateSlotName();
            if (m_MobileButtons != null) m_MobileButtons.SetActive(!mapOpen);

            float stamina = input.Character.StaminaFraction;
            m_StaminaFill.fillAmount = stamina;
            // Sin aire: la barra se pone roja hasta que se recupera.
            m_StaminaFill.color = stamina < 0.2f ? UIColors.RojoFilete : UIColors.Oro;
            float target = stamina < 0.995f && !mapOpen ? 1f : 0f;
            m_StaminaFade.alpha = Mathf.MoveTowards(m_StaminaFade.alpha, target, Time.unscaledDeltaTime * 4f);

            UpdateWeapon(input.Character, mapOpen);
        }

        /// <summary>
        /// La mira en rojo cuando hay un rival en la mira (el que el ataque va a buscar), y la
        /// marca de impacto un instante cuando un golpe propio entra: mas grande y roja si tumbo.
        /// </summary>
        void UpdateCrosshair(ClientInputSender input)
        {
            var character = input.Character;
            if (m_HitSource != character)
            {
                if (m_HitSource != null) m_HitSource.HitConfirmed -= OnHitConfirmed;
                m_HitSource = character;
                if (m_HitSource != null) m_HitSource.HitConfirmed += OnHitConfirmed;
            }

            var color = input.CurrentAssistTarget != null ? UIColors.RojoFilete : UIColors.Crema;
            foreach (var tick in m_CrossTicks) tick.color = color;
            Bloom(character);

            bool showHit = Time.unscaledTime < m_HitUntil;
            if (m_HitMarker.gameObject.activeSelf != showHit) m_HitMarker.gameObject.SetActive(showHit);
            if (!showHit) return;

            float t = Mathf.Clamp01(1f - (m_HitUntil - Time.unscaledTime) / m_HitDuration);
            m_HitMarker.localScale = Vector3.one * ((m_HitLethal ? 1.35f : 1f) * (1f + 0.25f * t));
            var hitColor = m_HitLethal ? UIColors.RojoFilete : Color.white;
            hitColor.a = 1f - t * 0.6f;
            foreach (var tick in m_HitTicks) tick.color = hitColor;
        }

        void OnHitConfirmed(bool lethal)
        {
            // Un golpe que tumba no lo pisa un tick de daño que llega justo despues.
            if (Time.unscaledTime < m_HitUntil && m_HitLethal && !lethal) return;
            m_HitLethal = lethal;
            m_HitDuration = lethal ? k_HitMarkerSeconds * 2f : k_HitMarkerSeconds;
            m_HitUntil = Time.unscaledTime + m_HitDuration;
        }

        void OnDestroy()
        {
            if (m_HitSource != null) m_HitSource.HitConfirmed -= OnHitConfirmed;
            ClientInputSender.SlotChanged -= OnSlotChanged;
        }

        void OnSlotChanged(int slot)
        {
            var input = ClientInputSender.LocalInstance;
            var action = input != null ? input.SlotAction(slot) : null;
            if (action == null || m_SlotName == null) return;
            m_SlotName.text = slot == ClientInputSender.SlotFierro && input.Character != null
                ? WeaponRules.DisplayName(input.Character.Weapon)
                : FootballNames.Name(action.Config.DisplayedName);
            m_SlotNameUntil = Time.unscaledTime + 1.2f;
        }

        /// <summary>El nombre se ve entero un segundo y se apaga en el ultimo cuarto.</summary>
        void UpdateSlotName()
        {
            if (m_SlotNameFade == null) return;
            float left = m_SlotNameUntil - Time.unscaledTime;
            m_SlotNameFade.alpha = Mathf.Clamp01(left / 0.3f);
        }

        /// <summary>El arma y sus balas. Sin arma (todos los modos menos la extraccion) no hay nada.</summary>
        void UpdateWeapon(GameplayObjects.Character.ServerCharacter character, bool mapOpen)
        {
            var weapon = character.Weapon;
            bool has = weapon != Weapon.None && !mapOpen;
            if (m_WeaponPanel.activeSelf != has) m_WeaponPanel.SetActive(has);
            if (m_FireButton != null && m_FireButton.gameObject.activeSelf != has) m_FireButton.gameObject.SetActive(has);
            if (!has) return;

            int ammo = character.Ammo;
            m_WeaponName.text = m_IsTouch ? WeaponRules.DisplayName(weapon) : WeaponRules.DisplayName(weapon) + "  <size=70%>[Q]</size>";
            m_WeaponAmmo.text = ammo + " / " + WeaponRules.Ammo(weapon);
            // Sin balas, en rojo y el boton apagado.
            m_WeaponAmmo.color = ammo > 0 ? UIColors.Oro : UIColors.RojoFilete;
            bool inHand = ControlSettings.PowerInventory && ClientInputSender.SelectedSlot == ClientInputSender.SlotFierro;
            m_WeaponInHand.enabled = inHand;
            m_WeaponBack.transform.localScale = inHand ? new Vector3(1.08f, 1.08f, 1f) : Vector3.one;
            if (m_FireButton != null)
            {
                m_FireButton.interactable = ammo > 0;
                if (m_FireLabel != null) m_FireLabel.text = ammo > 0 ? "FIERRO" : "SIN BALAS";
            }
        }

        // ── Ayudas de armado ──────────────────────────────────────────────────────────────────

        static void Center(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        static void Corner(RectTransform rect, Vector2 anchor, Vector2 position)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
        }

        // La mira se abre mientras el personaje se mueve: el tiro va con desvio (WeaponRules.Spread).
        // Quieto, cerrada: va exacto donde apunta.
        Vector3 m_LastPosition;
        bool m_HasLastPosition;
        float m_Bloom;
        Vector2[] m_TickBase;

        void Bloom(Component character)
        {
            if (character == null || m_CrossTicks.Count == 0) return;
            if (m_TickBase == null)
            {
                m_TickBase = new Vector2[m_CrossTicks.Count];
                for (int i = 0; i < m_CrossTicks.Count; i++) m_TickBase[i] = m_CrossTicks[i].rectTransform.anchoredPosition;
            }

            var position = character.transform.position;
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            var step = position - m_LastPosition;
            step.y = 0f;
            bool moving = m_HasLastPosition && step.magnitude / dt > 0.4f;
            m_LastPosition = position;
            m_HasLastPosition = true;

            m_Bloom = Mathf.MoveTowards(m_Bloom, moving ? 1f : 0f, dt * 6f);
            for (int i = 0; i < m_CrossTicks.Count; i++)
            {
                var basePos = m_TickBase[i];
                if (basePos.sqrMagnitude < 1f) continue; // el punto del medio no se mueve
                m_CrossTicks[i].rectTransform.anchoredPosition = basePos + basePos.normalized * (5f * m_Bloom);
            }
        }

        static void Tick(RectTransform parent, Vector2 position, Vector2 size)
        {
            var rect = UIKit.NewRect(parent, "Raya");
            Center(rect, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = UIColors.Crema;
            image.raycastTarget = false;
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(UIColors.Tinta.r, UIColors.Tinta.g, UIColors.Tinta.b, 0.8f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }

        static Sprite s_White;

        /// <summary>Un Image Filled necesita sprite para recortar; uno blanco de 4x4 alcanza.</summary>
        static Sprite WhiteSprite()
        {
            if (s_White != null) return s_White;
            var texture = new Texture2D(4, 4);
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            texture.SetPixels32(pixels);
            texture.Apply();
            s_White = Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
            return s_White;
        }
    }
}
