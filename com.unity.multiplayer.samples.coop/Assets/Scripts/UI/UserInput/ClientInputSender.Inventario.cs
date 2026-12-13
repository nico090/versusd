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
    // Los poderes como inventario: slots, rueda, teclas 1-2-3-Q y el fierro.
    public partial class ClientInputSender
    {
        // ── Inventario de poderes (tipo Fortnite) ─────────────────────────────────────────────

        public const int SlotGolpe = 0;

        public const int SlotPoder = 1;

        public const int SlotTruco = 2;

        public const int SlotFierro = 3;

        public const int SlotCount = 4;

        /// <summary>Lo que el jugador local tiene en la mano: el click izquierdo usa esto.</summary>
        public static int SelectedSlot { get; private set; }

        /// <summary>Cambio lo que tiene en la mano (para la HUD).</summary>
        public static event Action<int> SlotChanged;

        /// <summary>La accion de una ranura, o null si esa ranura esta vacia (sin truco, sin arma).</summary>
        public Actions.Action SlotAction(int slot)
        {
            ActionState state = slot == SlotGolpe ? actionState1 : slot == SlotPoder ? actionState2 : slot == SlotTruco ? actionState3 : null;
            if (slot == SlotFierro)
            {
                return m_ServerCharacter != null && m_ServerCharacter.Weapon != Weapon.None
                    ? GameDataSource.Instance.WeaponPrototype(m_ServerCharacter.Weapon)
                    : null;
            }

            return state != null && GameDataSource.Instance.TryGetActionPrototypeByID(state.actionID, out var action) ? action : null;
        }

        /// <summary>
        /// Si se puede tener en la mano. El arma sin balas no: se vuelve sola al golpe (ver
        /// UpdatePowerInventory) y la rueda la saltea.
        /// </summary>
        bool SlotAvailable(int slot)
        {
            if (slot == SlotFierro && m_ServerCharacter != null && m_ServerCharacter.Ammo <= 0) return false;
            return SlotAction(slot) != null;
        }

        void SelectSlot(int slot)
        {
            if (slot == SelectedSlot || !SlotAvailable(slot)) return;
            SelectedSlot = slot;
            CancelSkillInput();
            SlotChanged?.Invoke(slot);
        }

        /// <summary>
        /// Cierra la mira de zona (o la carga) que este abierta, sin tirar nada. Al cambiar de mano
        /// el circulo del poder anterior quedaba en el piso esperando un click.
        /// </summary>
        void CancelSkillInput()
        {
            if (m_CurrentSkillInput == null) return;
            var input = m_CurrentSkillInput;
            m_CurrentSkillInput = null;
            m_CurrentSkillInputButton = null;
            m_SkillInputEndedFrame = Time.frameCount;
            if (input != null) Destroy(input.gameObject);
        }

        /// <summary>Hasta cuando recarga cada poder, segun lo que avisa el servidor.</summary>
        readonly Dictionary<ActionID, float> m_LocalCooldownUntil = new Dictionary<ActionID, float>();

        bool IsOnLocalCooldown(ActionID actionID) =>
            m_LocalCooldownUntil.TryGetValue(actionID, out var until) && Time.time < until;

        /// <summary>La siguiente ranura con algo, para un lado o el otro, dando la vuelta.</summary>
        void CycleSlot(int direction)
        {
            for (int i = 1; i < SlotCount; i++)
            {
                int slot = ((SelectedSlot + direction * i) % SlotCount + SlotCount) % SlotCount;
                if (!SlotAvailable(slot)) continue;
                SelectSlot(slot);
                return;
            }
        }

        /// <summary>
        /// Usa lo que hay en la mano. Lo que se puede repetir se queda en la mano, como en Fortnite;
        /// un poder de recarga larga la devuelve al golpe (ver <see cref="ReturnToGolpeIfSpent"/>).
        /// </summary>
        void UseSelectedSlot(InputAction sourceButton)
        {
            if (SelectedSlot == SlotFierro)
            {
                FireWeapon();
                return;
            }

            var action = SlotAction(SelectedSlot);
            if (action == null) return;
            RequestAction(action.ActionID, SkillTriggerStyle.MouseClick, sourceButton: sourceButton);
        }

        /// <summary>Lo ultimo que se le dijo al servidor sobre el arma en la mano (null: nada todavia).</summary>
        bool? m_SentFirearmDrawn;

        /// <summary>
        /// Avisa si el arma esta en la mano o guardada, para que todos la vean donde corresponde.
        /// Con el inventario, en la mano solo si es lo elegido; sin el, siempre que haya arma.
        /// </summary>
        void SyncFirearmDrawn()
        {
            if (m_ServerCharacter.Weapon == Weapon.None)
            {
                m_SentFirearmDrawn = null;
                return;
            }

            bool drawn = !ControlSettings.PowerInventory || SelectedSlot == SlotFierro;
            if (m_SentFirearmDrawn == drawn) return;
            m_SentFirearmDrawn = drawn;
            m_ServerCharacter.CmdSetFirearmDrawn(drawn);
        }

        /// <summary>Rueda, botones del joystick y lo que se quedo sin arma: todo lo que cambia la mano.</summary>
        void UpdatePowerInventory()
        {
            SyncFirearmDrawn();

            if (!ControlSettings.PowerInventory)
            {
                if (SelectedSlot != SlotGolpe) { SelectedSlot = SlotGolpe; SlotChanged?.Invoke(SlotGolpe); }
                return;
            }

            // Se quedo sin lo que tenia en la mano (perdio el arma, sin balas, cambio el basico): al golpe.
            if (!SlotAvailable(SelectedSlot)) { SelectedSlot = SlotGolpe; SlotChanged?.Invoke(SlotGolpe); }

            // La rueda: para abajo, la siguiente; como en Fortnite. Con Alt el mouse anda suelto.
            var mouse = Mouse.current;
            if (mouse != null && UnityEngine.Cursor.lockState == CursorLockMode.Locked)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll < -0.01f) CycleSlot(1);
                else if (scroll > 0.01f) CycleSlot(-1);
            }

            var pad = Gamepad.current;
            if (pad != null)
            {
                if (pad.rightShoulder.wasPressedThisFrame) CycleSlot(1);
                if (pad.leftShoulder.wasPressedThisFrame) CycleSlot(-1);
            }
        }

        void OnAction5Performed(InputAction.CallbackContext obj) => RequestAction(GameDataSource.Instance.Emote1ActionPrototype.ActionID, SkillTriggerStyle.Keyboard);

        void OnAction6Performed(InputAction.CallbackContext obj) => RequestAction(GameDataSource.Instance.Emote2ActionPrototype.ActionID, SkillTriggerStyle.Keyboard);

        void OnAction7Performed(InputAction.CallbackContext obj) => RequestAction(GameDataSource.Instance.Emote3ActionPrototype.ActionID, SkillTriggerStyle.Keyboard);

        void OnAction8Performed(InputAction.CallbackContext obj) => RequestAction(GameDataSource.Instance.Emote4ActionPrototype.ActionID, SkillTriggerStyle.Keyboard);

        /// <summary>Cuando se puede volver a disparar, del lado del cliente: para el retroceso.</summary>
        float m_NextLocalFire;

        /// <summary>Lo prende el boton del arma del celular; se consume en el frame siguiente.</summary>
        public static bool MobileFirePressed { get; set; }

        /// <summary>
        /// Pide el disparo del arma que lleva, si tiene balas. El servidor igual vuelve a mirar
        /// arma, balas y modo: esto solo ahorra un pedido que no va a salir.
        /// </summary>
        void FireWeapon()
        {
            var weapon = m_ServerCharacter.Weapon;
            if (weapon == Weapon.None || m_ServerCharacter.Ammo <= 0) return;
            var prototype = GameDataSource.Instance.WeaponPrototype(weapon);
            if (prototype == null) return;
            RequestAction(prototype.ActionID, SkillTriggerStyle.Keyboard);

            // El retroceso sale ya, sin esperar al servidor: esperar el viaje de ida y vuelta se
            // siente como un arma que responde tarde. Solo si el enfriamiento local dejaria tirar.
            if (Time.time >= m_NextLocalFire)
            {
                m_NextLocalFire = Time.time + WeaponRules.ReuseSeconds(weapon);
                ShoulderCamera.Kick(weapon == Weapon.Escopeta ? 2.6f : weapon == Weapon.Bengalero ? 1.6f : 1.1f);
            }
        }
    }
}
