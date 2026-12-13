using VersusD.Gameplay.Configuration;
using System;
using System.Collections.Generic;
using VersusD.Gameplay.Actions;
using VersusD.Gameplay.UserInput;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.UI;
using VersusD.Gameplay.UI.Style;
using Action = VersusD.Gameplay.Actions.Action;
using SkillTriggerStyle = VersusD.Gameplay.UserInput.ClientInputSender.SkillTriggerStyle;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// Provides logic for a Hero Action Bar with attack, skill buttons and a button to open emotes panel
    /// This bar tracks button clicks on hero action buttons for later use by ClientInputSender
    /// </summary>
    public class HeroActionBar : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("The button that activates the basic action (comparable to right-clicking the mouse)")]
        UIHUDButton m_BasicActionButton;

        [SerializeField]
        [Tooltip("The button that activates the hero's first special move")]
        UIHUDButton m_SpecialAction1Button;

        [SerializeField]
        [Tooltip("The button that activates the hero's second special move")]
        UIHUDButton m_SpecialAction2Button;

        [SerializeField]
        [Tooltip("The button that opens/closes the Emote bar")]
        UIHUDButton m_EmoteBarButton;

        [SerializeField]
        [Tooltip("The Emote bar that will be enabled or disabled when clicking the Emote bar button")]
        GameObject m_EmotePanel;

        /// <summary>
        /// Our input-sender. Initialized in RegisterInputSender()
        /// </summary>
        ClientInputSender m_InputSender;

        [SerializeField]
        InputActionReference m_ToggleEmoteBarAction;

        /// <summary>
        /// Identifiers for the buttons on the action bar.
        /// </summary>
        enum ActionButtonType
        {
            BasicAction,
            Special1,
            Special2,
            EmoteBar,
        }

        /// <summary>
        /// Cached UI information about one of the buttons on the action bar.
        /// Takes care of registering/unregistering click-event messages,
        /// and routing the events into HeroActionBar.
        /// </summary>
        class ActionButtonInfo
        {
            public readonly ActionButtonType Type;
            public readonly UIHUDButton Button;
            public readonly UITooltipDetector Tooltip;

            /// <summary> T
            /// The current Action that is used when this button is pressed.
            /// </summary>
            public Action CurAction;

            readonly HeroActionBar m_Owner;

            public ActionButtonInfo(ActionButtonType type, UIHUDButton button, HeroActionBar owner)
            {
                Type = type;
                Button = button;
                Tooltip = button.GetComponent<UITooltipDetector>();
                m_Owner = owner;
            }

            public void RegisterEventHandlers()
            {
                Button.OnPointerDownEvent += OnClickDown;
                Button.OnPointerUpEvent += OnClickUp;
            }

            public void UnregisterEventHandlers()
            {
                Button.OnPointerDownEvent -= OnClickDown;
                Button.OnPointerUpEvent -= OnClickUp;
            }

            void OnClickDown()
            {
                m_Owner.OnButtonClickedDown(Type);
            }

            void OnClickUp()
            {
                m_Owner.OnButtonClickedUp(Type);
            }
        }

        /// <summary>
        /// Dictionary of info about all the buttons on the action bar.
        /// </summary>
        Dictionary<ActionButtonType, ActionButtonInfo> m_ButtonInfo;

        /// <summary>
        /// Cache the input sender from a <see cref="ClientPlayerAvatar"/> and self-initialize.
        /// </summary>
        /// <param name="clientPlayerAvatar"></param>
        void RegisterInputSender(ClientPlayerAvatar clientPlayerAvatar)
        {
            if (!clientPlayerAvatar.TryGetComponent(out ClientInputSender inputSender))
            {
                Debug.LogError("ClientInputSender not found on ClientPlayerAvatar!", clientPlayerAvatar);
            }

            if (m_InputSender != null)
            {
                Debug.LogWarning($"Multiple ClientInputSenders in scene? Discarding sender belonging to {m_InputSender.gameObject.name} and adding it for {inputSender.gameObject.name} ");
            }

            m_InputSender = inputSender;
            m_InputSender.action1ModifiedCallback += Action1ModifiedCallback;
            m_InputSender.ActionCooldownStarted += OnActionCooldownStarted;

            Action action1 = null;
            if (m_InputSender.actionState1 != null)
            {
                GameDataSource.Instance.TryGetActionPrototypeByID(m_InputSender.actionState1.actionID, out action1);
            }

            UpdateActionButton(m_ButtonInfo[ActionButtonType.BasicAction], action1);

            Action action2 = null;
            if (m_InputSender.actionState2 != null)
            {
                GameDataSource.Instance.TryGetActionPrototypeByID(m_InputSender.actionState2.actionID, out action2);
            }

            UpdateActionButton(m_ButtonInfo[ActionButtonType.Special1], action2);

            Action action3 = null;
            if (m_InputSender.actionState3 != null)
            {
                GameDataSource.Instance.TryGetActionPrototypeByID(m_InputSender.actionState3.actionID, out action3);
            }

            UpdateActionButton(m_ButtonInfo[ActionButtonType.Special2], action3);
        }

        void Action1ModifiedCallback()
        {
            var action = GameDataSource.Instance.GetActionPrototypeByID(m_InputSender.actionState1.actionID);

            UpdateActionButton(m_ButtonInfo[ActionButtonType.BasicAction],
                action,
                m_InputSender.actionState1.selectable);
        }

        void DeregisterInputSender()
        {
            if (m_InputSender)
            {
                m_InputSender.action1ModifiedCallback -= Action1ModifiedCallback;
                m_InputSender.ActionCooldownStarted -= OnActionCooldownStarted;
            }

            m_InputSender = null;
        }

        // Finds whichever action-bar button (if any) is currently showing this actionID and
        // starts its cooldown shadow animation. An action not shown on any button (e.g. an
        // Emote) is simply ignored.
        void OnActionCooldownStarted(ActionID actionID, float duration)
        {
            foreach (var buttonInfo in m_ButtonInfo.Values)
            {
                if (buttonInfo.CurAction != null && buttonInfo.CurAction.ActionID == actionID)
                {
                    buttonInfo.Button.StartCooldown(duration);
                }
            }
        }

        void Awake()
        {
            m_ButtonInfo = new Dictionary<ActionButtonType, ActionButtonInfo>()
            {
                [ActionButtonType.BasicAction] = new ActionButtonInfo(ActionButtonType.BasicAction, m_BasicActionButton, this),
                [ActionButtonType.Special1] = new ActionButtonInfo(ActionButtonType.Special1, m_SpecialAction1Button, this),
                [ActionButtonType.Special2] = new ActionButtonInfo(ActionButtonType.Special2, m_SpecialAction2Button, this),
                [ActionButtonType.EmoteBar] = new ActionButtonInfo(ActionButtonType.EmoteBar, m_EmoteBarButton, this),
            };

            // En el celular no hay teclas: solo se apagan los textos del sample.
            bool touch = UnityEngine.InputSystem.Touchscreen.current != null && UnityEngine.InputSystem.Mouse.current == null
                         || Application.isMobilePlatform;
            TidyLabels(m_BasicActionButton, touch ? null : "1");
            TidyLabels(m_SpecialAction1Button, touch ? null : "2");
            TidyLabels(m_SpecialAction2Button, touch ? null : "3");

            m_ToggleEmoteBarAction.action.performed += OnToggleEmoteBarPerformed;

            ClientPlayerAvatar.LocalClientSpawned += RegisterInputSender;
            ClientPlayerAvatar.LocalClientDespawned += DeregisterInputSender;
        }

        void OnEnable()
        {
            foreach (ActionButtonInfo buttonInfo in m_ButtonInfo.Values)
            {
                buttonInfo.RegisterEventHandlers();
            }
        }

        void OnDisable()
        {
            foreach (ActionButtonInfo buttonInfo in m_ButtonInfo.Values)
            {
                buttonInfo.UnregisterEventHandlers();
            }
        }

        void OnDestroy()
        {
            DeregisterInputSender();

            m_ToggleEmoteBarAction.action.performed -= OnToggleEmoteBarPerformed;

            ClientPlayerAvatar.LocalClientSpawned -= RegisterInputSender;
            ClientPlayerAvatar.LocalClientDespawned -= DeregisterInputSender;
        }

        // ── Lo que esta en la mano (poderes como inventario) ──────────────────────────────────

        const string k_InHandName = "EnLaMano";

        /// <summary>
        /// El boton de lo que esta en la mano se agranda y lleva una raya dorada abajo, como la
        /// ranura elegida en un shooter. Con el inventario apagado no se marca ninguno.
        /// </summary>
        void Update()
        {
            if (m_ButtonInfo == null) return;
            bool inventory = UserInput.ControlSettings.PowerInventory;
            int selected = UserInput.ClientInputSender.SelectedSlot;
            MarkInHand(m_ButtonInfo[ActionButtonType.BasicAction], inventory && selected == UserInput.ClientInputSender.SlotGolpe);
            MarkInHand(m_ButtonInfo[ActionButtonType.Special1], inventory && selected == UserInput.ClientInputSender.SlotPoder);
            MarkInHand(m_ButtonInfo[ActionButtonType.Special2], inventory && selected == UserInput.ClientInputSender.SlotTruco);
        }

        static void MarkInHand(ActionButtonInfo info, bool inHand)
        {
            var rect = (RectTransform)info.Button.transform;
            float goal = inHand ? 1.15f : 1f;
            float scale = Mathf.Lerp(rect.localScale.x, goal, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
            rect.localScale = new Vector3(scale, scale, 1f);

            var mark = rect.Find(k_InHandName);
            if (mark == null)
            {
                if (!inHand) return;
                var go = new GameObject(k_InHandName, typeof(RectTransform), typeof(UnityEngine.UI.Image));
                var markRect = (RectTransform)go.transform;
                markRect.SetParent(rect, false);
                markRect.anchorMin = new Vector2(0.15f, 0f);
                markRect.anchorMax = new Vector2(0.85f, 0f);
                markRect.pivot = new Vector2(0.5f, 1f);
                markRect.anchoredPosition = new Vector2(0f, -4f);
                markRect.sizeDelta = new Vector2(0f, 6f);
                var image = go.GetComponent<UnityEngine.UI.Image>();
                image.color = UIColors.Oro;
                image.raycastTarget = false;
                mark = markRect;
            }

            if (mark.gameObject.activeSelf != inHand) mark.gameObject.SetActive(inHand);
        }

        void OnToggleEmoteBarPerformed(InputAction.CallbackContext obj)
        {
            if (obj.performed)
            {
                m_ButtonInfo[ActionButtonType.EmoteBar].Button.OnPointerUpEvent.Invoke();
            }
        }

        void OnButtonClickedDown(ActionButtonType buttonType)
        {
            if (buttonType == ActionButtonType.EmoteBar)
            {
                return; // this is the "emote" button; we won't do anything until they let go of the button
            }

            if (m_InputSender == null)
            {
                //nothing to do past this point if we don't have an InputSender.
                return;
            }

            var action = m_ButtonInfo[buttonType].CurAction;

            if (TouchSkillAim.IsAvailable)
            {
                // The button doubles as an aim stick: dragging out of it swings the aim. This is the
                // only way to aim on a phone — touch used to count as movement input, so the aim was
                // whichever way the character happened to be walking.
                TouchSkillAim.BeginAiming(m_ButtonInfo[buttonType].Button.transform as RectTransform);

                // An instant skill fires when the finger *lifts*, so there is something to aim
                // during. A charge-up skill (anything with an ActionInput — the Archer's charged
                // shot, the Tank's shield) still fires on press, because pressing is what starts
                // the charge; it is aimed by the same drag and resolves against the live aim when
                // the charge is released.
                if (action.Config.ActionInput == null)
                {
                    return;
                }
            }

            // send input to begin the action associated with this button
            m_InputSender.RequestAction(action.ActionID, SkillTriggerStyle.UI);
        }

        void OnButtonClickedUp(ActionButtonType buttonType)
        {
            if (buttonType == ActionButtonType.EmoteBar)
            {
                m_EmotePanel.SetActive(!m_EmotePanel.activeSelf);
                return;
            }

            if (m_InputSender == null)
            {
                //nothing to do past this point if we don't have an InputSender.
                return;
            }

            var action = m_ButtonInfo[buttonType].CurAction;

            // The other half of the touch aim. For an instant skill this is where it actually
            // fires, along whatever direction the drag ended on; for a charge-up it is the usual
            // release. Either way EndAiming leaves that direction readable for a moment, because
            // the request queued here isn't resolved until the next FixedUpdate.
            if (TouchSkillAim.IsAvailable)
            {
                m_InputSender.RequestAction(action.ActionID,
                    action.Config.ActionInput == null ? SkillTriggerStyle.UI : SkillTriggerStyle.UIRelease);
                TouchSkillAim.EndAiming();
                return;
            }

            // send input to complete the action associated with this button
            m_InputSender.RequestAction(action.ActionID, SkillTriggerStyle.UIRelease);
        }

        void UpdateActionButton(ActionButtonInfo buttonInfo, Action action, bool isClickable = true)
        {
            bool shown = action != null
                         && UIPowerIcons.Apply(buttonInfo.Button.image, action.Config.DisplayedName, action.Config.Icon);
            buttonInfo.Button.gameObject.SetActive(shown);
            if (shown)
            {
                buttonInfo.Button.interactable = isClickable;
                buttonInfo.Tooltip.SetText(FootballNames.Description(action.Config.DisplayedName, action.Config.Description));
            }

            // store the action type so that we can retrieve it in click events
            buttonInfo.CurAction = action;
        }

        /// <summary>
        /// Los botones del prefab traen los textos del sample: "ATTACK", "SKILL 1" y "SKILL 2"
        /// estirados encima del icono, y abajo un numero de tecla que no coincide con el juego.
        /// Se apagan y en su lugar va una chapita con la tecla real, en la esquina.
        /// </summary>
        static void TidyLabels(UIHUDButton button, string key)
        {
            foreach (var legacy in button.GetComponentsInChildren<Text>(true)) legacy.gameObject.SetActive(false);
            if (key == null || button.transform.Find("Tecla") != null) return;

            var go = new GameObject("Tecla", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(button.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(-6f, 6f);
            rect.sizeDelta = new Vector2(26f, 26f);
            var back = go.AddComponent<Image>();
            back.sprite = HudSkin.PanelSprite;
            back.type = Image.Type.Sliced;
            back.color = UIColors.Oro;
            back.raycastTarget = false;

            var label = new GameObject("Texto", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.rectTransform.SetParent(rect, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            label.text = key;
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = 18f;
            label.color = UIColors.Tinta;
            label.raycastTarget = false;
            if (UIFonts.Display != null) label.font = UIFonts.Display;
        }
    }
}
