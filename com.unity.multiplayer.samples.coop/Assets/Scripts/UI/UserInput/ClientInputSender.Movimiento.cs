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
    // Moverse, correr y saltar.
    public partial class ClientInputSender
    {
        /// <summary>
        /// Where the player is running, in world space, or false if they are standing still.
        /// </summary>
        /// <remarks>
        /// Taken through the same camera-relative basis the movement itself uses, so "the way I am
        /// running" means the same thing to the aim as it does to the legs.
        /// </remarks>
        bool TryGetMoveDirection(out Vector3 direction)
        {
            direction = Vector3.zero;

            // BOTH sources, combined exactly as the movement code itself does. The on-screen
            // joystick does not feed the Move action — it publishes through its own static and is
            // added in at the point movement is applied — so reading only the action returns zero
            // on a phone. That is the whole reason this had no effect on mobile: the aim fell
            // through to the character's facing, which is the server's and arrives late, so a hard
            // turn mid-chase still swung at where the player used to be looking.
            Vector2 move = m_MoveActionResolved != null ? m_MoveActionResolved.ReadValue<Vector2>() : Vector2.zero;
            move = Vector2.ClampMagnitude(move + MobileMovementJoystick.MovementInput, 1f);

            if (move.sqrMagnitude < 0.04f)
            {
                return false;
            }

            direction = CameraRelativeMove(move);
            return direction.sqrMagnitude > 0.001f;
        }

        /// <summary>
        /// Keeps the reticle on whoever the aim assist would actually correct a shot onto, so the
        /// mark the player sees and the foe the game picks can never disagree. That they used to
        /// disagree — an 80° soft-lock painting one foe while a skillshot flew at the cursor — is
        /// the single biggest reason aiming read as unpredictable.
        ///
        /// <para>Recomputed on a timer only to save physics queries; firing always resolves the
        /// assist fresh, so a stale frame here can never cost a hit.</para>
        /// </summary>
        // ── Correr y saltar ───────────────────────────────────────────────────────────────────

        bool m_SentSprint;

        bool m_SprintToggled;

        /// <summary>
        /// Shift corre (mantenido o alternado, segun Ajustes ▸ Controles) y la barra salta. En el
        /// celular se corre llevando el joystick a fondo, y se salta con el boton de la HUD.
        /// </summary>
        void UpdateSprintAndJump()
        {
            var keyboard = Keyboard.current;
            bool shiftHeld = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
            bool shiftDown = keyboard != null && (keyboard.leftShiftKey.wasPressedThisFrame || keyboard.rightShiftKey.wasPressedThisFrame);
            var pad = Gamepad.current;

            if (ControlSettings.ToggleSprint && shiftDown) m_SprintToggled = !m_SprintToggled;

            Vector2 move = m_MoveActionResolved != null ? m_MoveActionResolved.ReadValue<Vector2>() : Vector2.zero;
            bool moving = (move + MobileMovementJoystick.MovementInput).sqrMagnitude > 0.01f;
            // Al quedarse quieto se corta el "alternado": arrancar de nuevo es caminar.
            if (!moving) m_SprintToggled = false;

            bool sprint = (ControlSettings.ToggleSprint ? m_SprintToggled : shiftHeld)
                          || (pad != null && pad.leftStickButton.isPressed)
                          || MobileMovementJoystick.MovementInput.magnitude > 0.95f;

            // Para la camara (mas angulo de vision al correr): corre de verdad solo si se mueve y
            // le queda aire.
            LocalSprinting = sprint && moving && m_ServerCharacter.StaminaFraction > 0.02f;

            if (sprint != m_SentSprint)
            {
                m_SentSprint = sprint;
                m_ServerCharacter.CmdSetSprint(sprint);
            }

            bool jump = (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
                        || (pad != null && pad.buttonSouth.wasPressedThisFrame)
                        || MobileJumpPressed;
            MobileJumpPressed = false;
            if (jump) m_ServerCharacter.CmdJump();

            // El arma de fuego (solo extraccion): Q, el gatillo derecho o el boton del celular.
            // Leido directo del teclado, como correr y saltar: no toca el .inputactions.
            bool q = keyboard != null && keyboard.qKey.wasPressedThisFrame;
            bool trigger = pad != null && pad.rightTrigger.wasPressedThisFrame;
            bool mobileFire = MobileFirePressed;
            MobileFirePressed = false;

            if (ControlSettings.PowerInventory)
            {
                // Q pone el arma en la mano; el gatillo usa lo que haya en la mano. El boton del
                // celular sigue disparando directo: alla no hay click.
                if (q) SelectSlot(SlotFierro);
                if (trigger) UseSelectedSlot(null);
                if (mobileFire) FireWeapon();
            }
            else if (q || trigger || mobileFire)
            {
                FireWeapon();
            }
        }

        /// <summary>Lo prende el boton de saltar del celular; se consume en el frame siguiente.</summary>
        public static bool MobileJumpPressed { get; set; }

        /// <summary>True mientras el jugador local esta corriendo (Shift con aire y moviendose).</summary>
        public static bool LocalSprinting { get; private set; }
    }
}
