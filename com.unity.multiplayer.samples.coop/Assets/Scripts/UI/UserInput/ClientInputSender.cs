using System;
using System.Collections.Generic;
using VersusD.CameraUtils;
using VersusD.Gameplay.Actions;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.GameState;
using VersusD.Infrastructure;
using Mirror;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace VersusD.Gameplay.UserInput
{
    [RequireComponent(typeof(ServerCharacter))]
    public partial class ClientInputSender : NetworkBehaviour, IClientInputSource
    {
        const float k_MouseInputRaycastDistance = 100f;
        const float k_MoveSendRateSeconds = 0.04f;
        const float k_TargetMoveTimeout = 0.45f;

        float m_LastSentMove;

        LayerMask m_GroundLayerMask;

        [SerializeField] ServerCharacter m_ServerCharacter;
        [SerializeField] InputActionReference m_TargetAction;
        [SerializeField] InputActionReference m_Skill1Action;
        [SerializeField] InputActionReference m_PointAction;
        // Vector2 movement (WASD composite / gamepad stick / mobile joystick).
        [SerializeField] InputActionReference m_MoveAction;

        // The actual InputAction read each frame for directional movement. Resolved in
        // OnStartClient: uses m_MoveAction if it was wired in the prefab, otherwise falls
        // back to looking up "Move" in the same asset the other actions belong to (the
        // serialized reference was missing on PlayerAvatar.prefab, which silently disabled WASD).
        InputAction m_MoveActionResolved;
        [SerializeField] InputActionReference m_Action1;
        [SerializeField] InputActionReference m_Action2;
        [SerializeField] InputActionReference m_Action3;
        [SerializeField] InputActionReference m_Action5;
        [SerializeField] InputActionReference m_Action6;
        [SerializeField] InputActionReference m_Action7;
        [SerializeField] InputActionReference m_Action8;

        public event Action<ActionRequestData> ActionInputEvent;

        public enum SkillTriggerStyle
        {
            None,
            MouseClick,
            Keyboard,
            KeyboardRelease,
            UI,
            UIRelease,
        }

        bool IsReleaseStyle(SkillTriggerStyle style) =>
            style == SkillTriggerStyle.KeyboardRelease || style == SkillTriggerStyle.UIRelease;

        struct ActionRequest
        {
            public SkillTriggerStyle TriggerStyle;
            public ActionID RequestedActionID;
            public ulong TargetId;
            // The mouse button that asked for this, when a mouse button did. Carried through so a
            // charge-up skill started by a click knows which button has to come back up to end it.
            public InputAction SourceButton;
        }

        readonly ActionRequest[] m_ActionRequests = new ActionRequest[5];
        int m_ActionRequestCount;

        BaseActionInput m_CurrentSkillInput;
        // When the current charge-up style skill input was created, and how long we let it live.
        // A BaseActionInput blocks all clicking (see Update) until its key/button is released, so
        // a swallowed release event — e.g. the action-bar button turning non-interactable while
        // held — used to leave the player able to run around but unable to attack ever again.
        // This timeout guarantees it always ends.
        float m_SkillInputStartTime;
        const float k_MaxSkillInputHoldSeconds = 8f;
        // The mouse button that started m_CurrentSkillInput, if a mouse button started it. The
        // keyboard has always ended a charge through its KeyboardRelease request; a click had no
        // equivalent, so a charged skill fired with the right button (the Archer's charged shot,
        // the Tank's shield) never got its release and sat there until the timeout above — and
        // for those seconds every left click was swallowed by the m_CurrentSkillInput guard in
        // Update, which is why attacking with the mouse would intermittently do nothing while the
        // "1" key kept working.
        InputAction m_CurrentSkillInputButton;
        // true while the last frame sent a directional (WASD/stick) move, so we know
        // to send a single "stop" when the stick is released.
        bool m_WasDirectMoving;
        // The server drops movement commands it can't apply right now (e.g. while a knockback
        // or charge is in progress), so a single "stop" packet sent at that moment was lost and
        // the character kept running forever. Resend the stop a few times to cover that window.
        int m_PendingStopSends;
        const int k_StopResendCount = 4;
        Camera m_MainCamera;

        // ── Aiming ───────────────────────────────────────────────────────────────────────────
        // The aim is explicit and it is the single source of truth: the mouse cursor on desktop,
        // a drag out of the skill button on touch, the right stick on a gamepad.
        //
        // Two things used to sit here and are deliberately gone. First, a mode that latched to
        // whichever device the player had touched most recently, so walking with WASD quietly
        // switched aiming from "at the cursor" to "where the body faces" and back. Second, an
        // autonomous 80° soft-lock that picked a foe, swung the character round to face it and
        // painted the reticle on it — while a right-click skillshot ignored all of that and flew
        // at the cursor anyway. The reticle said one thing and the shot did another, which is
        // most of why aiming read as unpredictable.
        //
        // What is left is one narrow aim assist, resolved from the aim direction. The same call
        // draws the reticle and nudges the shot at fire time, so what you are shown is what you
        // get.

        // How far the assist will reach for a foe. Raised from 14 to match the distances the
        // ranged weapons actually fight at (bolts and the meteor reach ~18-20): an assist shorter
        // than the weapon meant the two classes that most need the help fought outside it.
        const float k_AimAssistRange = 20f;
        // Half-angle of the assist cone. A shot only snaps onto a foe this close to the aim, so
        // you hit essentially where you point and merely get the last couple of degrees for free.
        // Tightened from 20: at that width the cone reached well past what reads as "pointing at
        // him", and the assist was picking targets the player had not aimed at.
        const float k_AimAssistMaxAngle = 12f;

        // ── Mouse-only refinements ────────────────────────────────────────────────────────────
        // A cursor is a POINT, not a bearing, and the pure-angle score wasted that information:
        // a foe 2m away but 15 degrees off beat the foe your cursor was PARKED ON at 12m, because
        // near things subtend huge angles. These three constants make the cursor mean what a PC
        // player thinks it means. None of them apply to touch or gamepad aim, which really are
        // bearings and keep the pure-angle behaviour.

        // Hovering the cursor within this many metres of a foe picks that foe, full stop.
        // Tightened from 2.5, which is wider than a character and so fired on a foe merely
        // standing next to where the cursor actually was.
        const float k_CursorSnapRadius = 1.5f;
        // Beyond the snap radius, every metre between cursor and foe costs this many "virtual
        // degrees", so among foes in the cone the one nearest the cursor wins. Raised from 2 to
        // buy back some of the certainty the smaller snap radius gave up: the cursor now decides
        // more of the ordering, and does it by a smooth ramp rather than a hard radius.
        const float k_CursorDistanceWeightDegreesPerMetre = 3f;
        // Hysteresis: a challenger must beat the current target's score by this margin to steal
        // the lock. Without it two similar candidates trade the reticle several times a second,
        // and every trade re-aims the next shot — the flicker IS mis-aim. Eased from 6 alongside
        // the narrower cone: with fewer candidates qualifying at all there is less to flicker
        // between, and 6 degrees of hysteresis inside a 12-degree cone made deliberately switching
        // targets feel like the game was arguing with you.
        const float k_StickyTargetBonusDegrees = 4f;
        // How often the reticle's assist target is recomputed. Fire-time assist is always computed
        // fresh, so this rate only affects what's drawn.
        const float k_AimTargetInterval = 0.1f;
        float m_LastAimTargetUpdate;
        // The assist target this client last worked out, and the one it last told the server about.
        // The first is what the aim line is drawn from; the second stops the reticle update being
        // resent on every tick while the server's confirmation is still in flight.
        ServerCharacter m_LocalAssistTarget;
        ulong m_LastSentTargetId;
        // In PvP other players are the point of the fight, but the map is full of imps that would
        // otherwise win the "closest to my aim" contest. This many "virtual degrees" of bonus go to
        // a player candidate, so a foe player beats a nearby NPC unless the NPC is much better aligned.
        // Cut from 40, which was larger than the whole cone: any player anywhere inside it beat
        // every NPC unconditionally, so aiming point-blank at an imp still fired at a player off to
        // the side. At 15 the preference survives for genuinely comparable candidates and loses to
        // an NPC the player is clearly pointing at.
        const float k_PvPPlayerPriorityBonus = 15f;
        // Every metre between you and a candidate costs this many "virtual degrees", so among
        // otherwise comparable foes the near one wins. This is what makes the assist read as
        // "hit what's in front of me" rather than "hit whatever is best aligned", which at range
        // meant a distant foe two degrees off beat the one actually swinging at you.
        const float k_SelfDistanceWeightDegreesPerMetre = 1.5f;
        // Inside this radius an NPC is close enough that ignoring it is never what the player
        // meant — it is the imp already hitting them.
        const float k_PointBlankRange = 3.5f;
        // ...so it gets a bonus big enough to outweigh k_PvPPlayerPriorityBonus. The player
        // preference is the rule; a foe this close is the exception to it. Anything the cursor is
        // actually on still beats both, because that is an explicit choice rather than a guess.
        const float k_PointBlankBonus = 25f;
        // Eye height for the line-of-sight check, so we test against waist/chest-high geometry
        // instead of the floor under the characters' feet.
        const float k_AimEyeHeight = 1f;
        // Every character contributes several colliders, so 16 overflowed easily in a crowd (and an
        // overflow silently drops candidates — including the player you're aiming at).
        readonly Collider[] m_AimCandidateHits = new Collider[32];
        readonly RaycastHit[] m_LineOfFireHits = new RaycastHit[8];
        LayerMask m_AimCandidateMask;
        // Geometry that blocks line of fire. Mirrors PhysicsProjectile's blocker mask so
        // "if a projectile would hit a wall, the assist won't snap through it".
        LayerMask m_LineOfFireMask;

        // Rate-limited stream of the aim direction to the server. Actions that are aimed when they
        // are *released* rather than when they are requested — the Archer's charged shot, held for
        // up to a second — carry no direction in their request and read this instead.
        // See ServerCharacter.AimDirection.
        const float k_AimSendRateSeconds = 0.1f;
        // Don't spend a packet on the sub-degree jitter of a resting mouse.
        const float k_AimSendMinDegrees = 2f;
        float m_LastSentAimTime;
        Vector3 m_LastSentAimDirection;

        public event Action<Vector3> ClientMoveEvent;

        // Relays ServerCharacter.ActionCooldownStarted so UI (HeroActionBar) doesn't need to
        // know about ServerCharacter directly — same pattern as action1ModifiedCallback.
        public event Action<ActionID, float> ActionCooldownStarted;

        CharacterClass CharacterClass => m_ServerCharacter.CharacterClass;

        [SerializeField] PhysicsWrapper m_PhysicsWrapper;

        public ActionState actionState1 { get; private set; }
        public ActionState actionState2 { get; private set; }
        public ActionState actionState3 { get; private set; }
        public System.Action action1ModifiedCallback;

        ServerCharacter m_TargetServerCharacter;

        void Awake()
        {
            m_MainCamera = Camera.main;
        }

        /// <summary>
        /// The local player's input sender, for UI that needs to draw the aim. Null before the
        /// local player spawns and after it despawns.
        /// </summary>
        public static ClientInputSender LocalInstance { get; private set; }

        /// <summary>El personaje del jugador local.</summary>
        public ServerCharacter Character => m_ServerCharacter;

        /// <summary>Where the local player is aiming — the same value the skills resolve from.</summary>
        public Vector3 CurrentAimDirection => GetAimDirection();

        /// <summary>The ground point the local player is aiming at.</summary>
        public Vector3 CurrentAimPoint => GetAimPoint();

        /// <summary>
        /// The character the aim assist would correct a shot onto, or null. This is the client's own
        /// latest answer rather than the server-confirmed TargetId, so the drawn aim doesn't trail
        /// the cursor by a round-trip.
        /// </summary>
        public ServerCharacter CurrentAssistTarget => m_LocalAssistTarget;

        /// <summary>
        /// True on any frame the local player is actually feeding movement input — keys, stick or
        /// on-screen joystick alike.
        /// </summary>
        /// <remarks>
        /// Exists for the warm-up tutorial, which has to know that the player has moved without
        /// caring how. Reading the bindings a second time from outside would answer for the
        /// keyboard only and would go stale the moment anything is rebound; this is the same bool
        /// the movement command is sent from. Static because there is one local player, and
        /// cleared in <see cref="OnStopClient"/> so it can't survive the character it describes.
        /// </remarks>
        public static bool LocalMoveInputActive { get; private set; }

        /// <summary>
        /// Raised when the local player asks for an action — mouse, key or action-bar button.
        /// </summary>
        /// <remarks>
        /// Hung off <see cref="RequestAction"/> rather than off each call site because that is the
        /// single funnel every input route already passes through, so a tutorial step reading
        /// "press this" is satisfied by whichever of the three the player actually used. Key
        /// releases are not reported: they arrive as a second request for the same action and
        /// would otherwise count as a second press.
        /// </remarks>
        public static event Action<ActionID> LocalActionRequested;

        /// <summary>Where the shot leaves from, for drawing the aim line.</summary>
        public Vector3 AimOrigin => m_PhysicsWrapper.Transform.position;

        public override void OnStartClient()
        {
            if (!isOwned)
            {
                enabled = false;
                return;
            }

            LocalInstance = this;

            m_ServerCharacter.TargetIdChanged += OnTargetChanged;
            m_ServerCharacter.HeldNetworkObjectChanged += OnHeldNetworkObjectChanged;
            m_ServerCharacter.ActionCooldownStarted += OnActionCooldownStarted;

            if (CharacterClass.Skill1 &&
                GameDataSource.Instance.TryGetActionPrototypeByID(CharacterClass.Skill1.ActionID, out var action1))
                actionState1 = new ActionState { actionID = action1.ActionID, selectable = true };

            if (CharacterClass.Skill2 &&
                GameDataSource.Instance.TryGetActionPrototypeByID(CharacterClass.Skill2.ActionID, out var action2))
                actionState2 = new ActionState { actionID = action2.ActionID, selectable = true };

            if (CharacterClass.Skill3 &&
                GameDataSource.Instance.TryGetActionPrototypeByID(CharacterClass.Skill3.ActionID, out var action3))
                actionState3 = new ActionState { actionID = action3.ActionID, selectable = true };

            m_Action1.action.started += OnAction1Started;
            m_Action1.action.canceled += OnAction1Canceled;
            m_Action2.action.started += OnAction2Started;
            m_Action2.action.canceled += OnAction2Canceled;
            m_Action3.action.started += OnAction3Started;
            m_Action3.action.canceled += OnAction3Canceled;
            m_Action5.action.performed += OnAction5Performed;
            m_Action6.action.performed += OnAction6Performed;
            m_Action7.action.performed += OnAction7Performed;
            m_Action8.action.performed += OnAction8Performed;

            m_GroundLayerMask = LayerMask.GetMask("Ground");
            m_AimCandidateMask = LayerMask.GetMask("PCs", "NPCs");
            m_LineOfFireMask = LayerMask.GetMask("Default", "Environment");

            // Resolve the directional-movement action. Prefer the serialized reference, but
            // fall back to finding "Move" in the same asset as the other (wired) actions, so
            // WASD works even when m_MoveAction was left unassigned on the prefab. Enable it
            // explicitly so it reads regardless of how the rest of the map gets enabled.
            m_MoveActionResolved = m_MoveAction != null ? m_MoveAction.action : null;
            if (m_MoveActionResolved == null)
            {
                var asset = m_TargetAction != null ? m_TargetAction.asset : null;
                if (asset != null)
                {
                    m_MoveActionResolved = asset.FindAction("Move");
                }
            }
            m_MoveActionResolved?.Enable();
        }

        public override void OnStopClient()
        {
            if (LocalInstance == this)
            {
                LocalInstance = null;
                LocalMoveInputActive = false;
            }

            if (m_ServerCharacter)
            {
                m_ServerCharacter.TargetIdChanged -= OnTargetChanged;
                m_ServerCharacter.HeldNetworkObjectChanged -= OnHeldNetworkObjectChanged;
                m_ServerCharacter.ActionCooldownStarted -= OnActionCooldownStarted;
            }

            if (m_TargetServerCharacter)
                m_TargetServerCharacter.NetLifeState.LifeStateChanged -= OnTargetLifeStateChanged;

            m_Action1.action.started -= OnAction1Started;
            m_Action1.action.canceled -= OnAction1Canceled;
            m_Action2.action.started -= OnAction2Started;
            m_Action2.action.canceled -= OnAction2Canceled;
            m_Action3.action.started -= OnAction3Started;
            m_Action3.action.canceled -= OnAction3Canceled;
            m_Action5.action.performed -= OnAction5Performed;
            m_Action6.action.performed -= OnAction6Performed;
            m_Action7.action.performed -= OnAction7Performed;
            m_Action8.action.performed -= OnAction8Performed;
        }

        void OnTargetChanged(ulong previousValue, ulong newValue)
        {
            if (m_TargetServerCharacter)
                m_TargetServerCharacter.NetLifeState.LifeStateChanged -= OnTargetLifeStateChanged;

            m_TargetServerCharacter = null;

            var selection = NetworkIdentityUtils.FindByNetId((uint)newValue);
            if (selection != null && selection.TryGetComponent(out m_TargetServerCharacter))
                m_TargetServerCharacter.NetLifeState.LifeStateChanged += OnTargetLifeStateChanged;

            UpdateAction1();
        }

        void OnHeldNetworkObjectChanged(ulong previousValue, ulong newValue) => UpdateAction1();

        void OnActionCooldownStarted(ActionID actionID, float duration)
        {
            ActionCooldownStarted?.Invoke(actionID, duration);
            m_LocalCooldownUntil[actionID] = Time.time + duration;
            ReturnToGolpeIfSpent(actionID, duration);
        }

        /// <summary>Desde cuantos segundos de recarga un poder no se puede "seguir tirando".</summary>
        const float k_SpentCooldownSeconds = 2f;

        /// <summary>
        /// Un poder que no se puede volver a tirar enseguida (la lluvia, la grande, hacer tiempo,
        /// la bicicleta...) devuelve la mano al golpe apenas sale: quedarse con el en la mano
        /// dejaria el click muerto toda la recarga. Lo que se puede repetir se queda en la mano,
        /// como en Fortnite. Se decide cuando el servidor confirma que salio (empezo la recarga),
        /// asi un click sobre un poder que todavia recarga no cambia nada.
        /// </summary>
        void ReturnToGolpeIfSpent(ActionID actionID, float cooldown)
        {
            if (!ControlSettings.PowerInventory || cooldown < k_SpentCooldownSeconds) return;
            if (SelectedSlot != SlotPoder && SelectedSlot != SlotTruco) return;
            var action = SlotAction(SelectedSlot);
            if (action != null && action.ActionID == actionID) SelectSlot(SlotGolpe);
        }

        void OnTargetLifeStateChanged(LifeState previousValue, LifeState newValue) => UpdateAction1();

        /// <summary>
        /// The frame on which a targeting input last let go, so the click that dismissed it cannot
        /// also be read as a world click.
        /// </summary>
        /// <remarks>
        /// A ground-targeted power (the Mage's meteor, and anything else carrying an ActionInput)
        /// puts a reticle up and waits for a confirming click. That click is consumed by the
        /// reticle's own Update, which sends the action and tears itself down — clearing
        /// <see cref="m_CurrentSkillInput"/>. If the reticle's Update happens to run before this
        /// component's in the same frame, the guard below is already open by the time we look, and
        /// <c>WasPressedThisFrame</c> is still true for the very same press: the meteor goes out
        /// AND the basic attack fires off one click. Which of the two runs first is script
        /// execution order, so the bug comes and goes rather than failing honestly.
        /// </remarks>
        int m_SkillInputEndedFrame = -1;

        void FinishSkill()
        {
            m_CurrentSkillInput = null;
            m_CurrentSkillInputButton = null;
            m_SkillInputEndedFrame = Time.frameCount;
        }

        /// <summary>
        /// Ends the running charge-up input. Clears our reference first: OnReleaseKey destroys the
        /// input object, which calls back into FinishSkill, and we must not be left pointing at a
        /// dead one either way.
        /// </summary>
        void ReleaseCurrentSkillInput()
        {
            var input = m_CurrentSkillInput;
            m_CurrentSkillInput = null;
            m_CurrentSkillInputButton = null;
            m_SkillInputEndedFrame = Time.frameCount;
            input.OnReleaseKey();
        }

        void SendInput(ActionRequestData action)
        {
            ActionInputEvent?.Invoke(action);
            m_ServerCharacter.CmdPlayAction(action);
        }

        void FixedUpdate()
        {
            for (int i = 0; i < m_ActionRequestCount; ++i)
            {
                if (m_CurrentSkillInput != null)
                {
                    // Cleared here rather than left to the input object's OnDestroy: Destroy is
                    // deferred to the end of the frame, so anything else pressed in this same
                    // batch would still see a skill input in progress and be dropped.
                    // La mira de zona no se suelta: se cierra sola con el click que la tira.
                    if (IsReleaseStyle(m_ActionRequests[i].TriggerStyle) && !(m_CurrentSkillInput is AoeActionInput))
                        ReleaseCurrentSkillInput();
                }
                else if (!IsReleaseStyle(m_ActionRequests[i].TriggerStyle))
                {
                    var actionPrototype = GameDataSource.Instance.GetActionPrototypeByID(m_ActionRequests[i].RequestedActionID);
                    if (actionPrototype.Config.ActionInput != null)
                    {
                        // Recargando no se abre la mira de zona: no hay nada que tirar, y el
                        // circulo quedaba en el piso hasta el proximo click.
                        if (IsOnLocalCooldown(actionPrototype.ActionID)) continue;

                        var skillPlayer = Instantiate(actionPrototype.Config.ActionInput);
                        skillPlayer.Initiate(m_ServerCharacter, m_PhysicsWrapper.Transform.position, actionPrototype.ActionID, SendInput, FinishSkill);
                        m_CurrentSkillInput = skillPlayer;
                        m_CurrentSkillInputButton = m_ActionRequests[i].SourceButton;
                        m_SkillInputStartTime = Time.time;
                    }
                    else
                    {
                        PerformSkill(actionPrototype.ActionID, m_ActionRequests[i].TargetId);
                    }
                }
            }

            m_ActionRequestCount = 0;

            // Movement is directional only (WASD / gamepad / on-screen joystick). Click-to-move
            // was removed on purpose so that aiming/firing with the mouse no longer competes
            // with a walk-to-cursor command (left click just selects a target now).
            Vector2 moveInput = m_MoveActionResolved != null ? m_MoveActionResolved.ReadValue<Vector2>() : Vector2.zero;
            // The mobile on-screen joystick feeds movement through here too (it builds itself at
            // runtime; see MobileMovementJoystick).
            moveInput = Vector2.ClampMagnitude(moveInput + MobileMovementJoystick.MovementInput, 1f);
            bool moving = moveInput.sqrMagnitude > 0.01f;
            LocalMoveInputActive = moving;

            Vector3 moveDir = moving ? CameraRelativeMove(moveInput) : Vector3.zero;

            if (moving)
            {
                m_PendingStopSends = 0;
                if ((Time.time - m_LastSentMove) > k_MoveSendRateSeconds)
                {
                    m_LastSentMove = Time.time;
                    m_ServerCharacter.CmdSetMovementDirection(moveDir);
                    m_WasDirectMoving = true;
                }
            }
            else if (m_WasDirectMoving)
            {
                // stick/keys released — tell the server to stop, and queue a few repeats in
                // case the server was in a state where it had to ignore this one.
                m_WasDirectMoving = false;
                m_PendingStopSends = k_StopResendCount;
                m_ServerCharacter.CmdSetMovementDirection(Vector3.zero);
            }
            else if (m_PendingStopSends > 0 && (Time.time - m_LastSentMove) > k_MoveSendRateSeconds)
            {
                m_LastSentMove = Time.time;
                m_PendingStopSends--;
                m_ServerCharacter.CmdSetMovementDirection(Vector3.zero);
            }
        }

        // Con los poderes como inventario, 1-2-3 eligen que va en la mano en vez de dispararlo, y
        // soltar la tecla no hace nada: una carga la termina el boton que la empezo.
        void OnAction1Started(InputAction.CallbackContext obj) { if (ControlSettings.PowerInventory) SelectSlot(SlotGolpe); else RequestAction(actionState1.actionID, SkillTriggerStyle.Keyboard); }
        void OnAction1Canceled(InputAction.CallbackContext obj) { if (!ControlSettings.PowerInventory) RequestAction(actionState1.actionID, SkillTriggerStyle.KeyboardRelease); }
        void OnAction2Started(InputAction.CallbackContext obj) { if (ControlSettings.PowerInventory) SelectSlot(SlotPoder); else RequestAction(actionState2.actionID, SkillTriggerStyle.Keyboard); }
        void OnAction2Canceled(InputAction.CallbackContext obj) { if (!ControlSettings.PowerInventory) RequestAction(actionState2.actionID, SkillTriggerStyle.KeyboardRelease); }
        void OnAction3Started(InputAction.CallbackContext obj) { if (ControlSettings.PowerInventory) SelectSlot(SlotTruco); else RequestAction(actionState3.actionID, SkillTriggerStyle.Keyboard); }
        void OnAction3Canceled(InputAction.CallbackContext obj) { if (!ControlSettings.PowerInventory) RequestAction(actionState3.actionID, SkillTriggerStyle.KeyboardRelease); }

        void Update()
        {
            UpdateAimTarget();
            SendAimDirection();
            UpdateSprintAndJump();
            UpdatePowerInventory();

            // A charge started with a mouse button ends when that button comes back up. This has to
            // sit outside the click block below, because that block is skipped for as long as a
            // skill input is alive — which is precisely when the release matters. Tested by button
            // state rather than by a release event so a release that landed before the input
            // existed (a very fast click) still ends it on the next frame.
            //
            // Solo las cargas. La mira de zona (AoeActionInput) no termina al soltar: espera un
            // segundo click, que la tira y la cierra sola. Soltarla aca le sacaba la referencia
            // sin cerrarla, el circulo quedaba huerfano en el piso, y el click siguiente abria
            // otro encima.
            if (m_CurrentSkillInput != null && m_CurrentSkillInputButton != null
                && !(m_CurrentSkillInput is AoeActionInput)
                && !m_CurrentSkillInputButton.IsPressed())
            {
                ReleaseCurrentSkillInput();
            }

            // Safety net: never let a charge-up input (Tank's Shield Aura, Archer's charged shot)
            // hold the input system hostage. If its release never arrived, end it ourselves —
            // otherwise the hero can still run but every attack click is swallowed.
            if (m_CurrentSkillInput != null && (Time.time - m_SkillInputStartTime) > k_MaxSkillInputHoldSeconds)
            {
                // Una mira de zona olvidada se cierra sin tirar; una carga se suelta y sale.
                if (m_CurrentSkillInput is AoeActionInput) CancelSkillInput();
                else ReleaseCurrentSkillInput();
            }

            // Not merely "no reticle up" but "no reticle up, and none went down this frame":
            // see m_SkillInputEndedFrame.
            if (m_CurrentSkillInput == null && Time.frameCount != m_SkillInputEndedFrame)
            {
                // Left click: the basic attack (Skill1). It used to select a target instead, which
                // no longer has a job — the aim decides who gets hit, and the reticle follows the
                // aim rather than a click. Putting the attack on the left button is where a player
                // picking the game up reaches for it.
                //
                // Still routed through the input actions rather than read off Mouse.current, so the
                // bindings stay rebindable and a gamepad's face buttons keep working — but a press
                // that came from the touchscreen is dropped. A world tap used to be harmless (it
                // only selected a target); firing on it would mean every stray tap let off an
                // attack, and touch already has a better way in — the action-bar button, which can
                // be dragged to aim first.
                bool fromTouch = Touchscreen.current != null &&
                                 Touchscreen.current.primaryTouch.press.wasPressedThisFrame;
                bool blocked = fromTouch || IsTouchGestureActive();

                bool leftPressed = actionState1 != null && m_TargetAction.action.WasPressedThisFrame();
                // Right click: the class power (Skill2). Not every class defines one, hence the guard.
                bool rightPressed = actionState2 != null && m_Skill1Action.action.WasPressedThisFrame();

                // The UI test runs only on the frame a button actually went down: it costs a
                // raycast, and asking once per click is both cheaper and more accurate than asking
                // every frame off a pointer state that lags by one.
                if ((leftPressed || rightPressed) && !blocked && !IsPointerOverClickableUI())
                {
                    if (ControlSettings.PowerInventory)
                    {
                        // Izquierdo: lo que esta en la mano. Derecho: el golpe, siempre, para no
                        // tener que cambiar de mano para defenderse.
                        if (leftPressed) UseSelectedSlot(m_TargetAction.action);
                        else if (rightPressed)
                            RequestAction(actionState1.actionID, SkillTriggerStyle.MouseClick,
                                sourceButton: m_Skill1Action.action);
                    }
                    else
                    {
                        if (leftPressed)
                            RequestAction(actionState1.actionID, SkillTriggerStyle.MouseClick,
                                sourceButton: m_TargetAction.action);

                        if (rightPressed)
                            RequestAction(actionState2.actionID, SkillTriggerStyle.MouseClick,
                                sourceButton: m_Skill1Action.action);
                    }
                }
            }
        }

        // Scratch for the click-time UI test. Reused so a click doesn't allocate.
        PointerEventData m_UiPointerData;
        readonly List<RaycastResult> m_UiRaycastResults = new List<RaycastResult>();

        /// <summary>
        /// Whether the cursor is over UI that would actually do something with a click.
        /// </summary>
        /// <remarks>
        /// <para>This used to be <c>EventSystem.IsPointerOverGameObject()</c>, which answers "is
        /// there any graphic under the pointer" — and the HUD is full of graphics that are not
        /// buttons. The action bar's own backdrop is a 575×128 image at 2% opacity sitting behind
        /// the skill buttons, the emote bar has a twin, and the party HUD contributes name labels
        /// and portraits. All of them are invisible or decorative, all of them answered "yes", and
        /// every attack click that landed on one was silently thrown away. That is why attacking
        /// with the mouse dropped hits in some corners of the screen and never anywhere else, with
        /// every class, while the "1" key — which does not pass through here — always worked.</para>
        ///
        /// <para>So the question asked is the narrower one that was always meant: would this click
        /// be delivered to something? A backdrop takes no click and no longer eats one; a skill
        /// button still does, which is what stops a press on the action bar from also swinging.</para>
        /// </remarks>
        bool IsPointerOverClickableUI()
        {
            var eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                return false;
            }

            m_UiPointerData ??= new PointerEventData(eventSystem);
            m_UiPointerData.position = m_PointAction.action.ReadValue<Vector2>();

            m_UiRaycastResults.Clear();
            eventSystem.RaycastAll(m_UiPointerData, m_UiRaycastResults);

            for (int i = 0; i < m_UiRaycastResults.Count; i++)
            {
                var hit = m_UiRaycastResults[i].gameObject;
                if (hit == null)
                {
                    continue;
                }

                // GetEventHandler walks up the hierarchy, so hitting a button's icon still finds
                // the button. Down is checked as well as click: the action bar's charge-up buttons
                // act on press, not on release.
                if (ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit) != null
                    || ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit) != null)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// True while a touch widget owns the current gesture, so a press meant for the joystick,
        /// the zoom bar or a camera swing doesn't also fire a skill.
        /// </summary>
        static bool IsTouchGestureActive() =>
            MobileMovementJoystick.IsActive || MobileZoomBar.IsActive || TouchCameraOrbit.IsActive;

        // Converts a 2D move input (WASD/stick) into a world-space direction on the ground plane,
        // relative to the camera so "up" always means "away from camera". Built from the camera's
        // orbit yaw rather than its transform — the orbital follow damps its position, so a basis
        // taken from the transform lags the orbit while the camera is being swung and slides around
        // under the player's thumb. See CameraOrbitYaw.
        Vector3 CameraRelativeMove(Vector2 input) => CameraOrbitYaw.ToWorldDirection(input);

        void UpdateAction1()
        {
            var heldNetId = NetworkIdentityUtils.FindByNetId((uint)m_ServerCharacter.HeldNetworkObject);
            bool isHoldingNetworkObject = heldNetId != null;

            var selection = NetworkIdentityUtils.FindByNetId((uint)m_ServerCharacter.TargetId);
            ulong selectionNetObjId = selection != null ? (ulong)(uint)selection.netId : 0;

            var isSelectable = true;
            if (isHoldingNetworkObject)
            {
                actionState1.actionID = GameDataSource.Instance.DropActionPrototype.ActionID;
            }
            else if (m_ServerCharacter.TargetId != 0 && selection != null && selection.TryGetComponent(out PickUpState pickUpState))
            {
                actionState1.actionID = GameDataSource.Instance.PickUpActionPrototype.ActionID;
            }
            else if (!GameDataSource.IsPvPMode
                     && m_ServerCharacter.TargetId != 0
                     && selection != null
                     && selectionNetObjId != m_ServerCharacter.NetworkObjectId
                     && selection.TryGetComponent(out ServerCharacter charState)
                     && !charState.IsNpc)
            {
                // Co-op only: targeting a fellow player offers Revive (usable when they're
                // down). In PvP other players are enemies, so we keep Skill1 to attack them.
                actionState1.actionID = GameDataSource.Instance.ReviveActionPrototype.ActionID;
                isSelectable = charState.NetLifeState.LifeState != LifeState.Alive;
            }
            else
            {
                actionState1.SetActionState(CharacterClass.Skill1.ActionID);
            }

            actionState1.selectable = isSelectable;
            action1ModifiedCallback?.Invoke();
        }

        public class ActionState
        {
            public ActionID actionID { get; internal set; }
            public bool selectable { get; internal set; }

            internal void SetActionState(ActionID newActionID, bool isSelectable = true)
            {
                actionID = newActionID;
                selectable = isSelectable;
            }
        }
    }
}
