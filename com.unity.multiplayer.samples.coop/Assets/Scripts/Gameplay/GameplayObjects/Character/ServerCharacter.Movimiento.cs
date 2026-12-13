using System;
using System.Collections;
using Mirror;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Actions;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects.Character.AI;
using Unity.Multiplayer.Samples.BossRoom;
using UnityEngine;
using UnityEngine.Serialization;
using Action = VersusD.Gameplay.Actions.Action;

namespace VersusD.Gameplay.GameplayObjects.Character
{
    // Input de movimiento, aguante, correr, saltar y hacia donde apunta.
    public partial class ServerCharacter
    {
        /// <summary>
        /// RPC to send inputs for this character from a client to a server.
        /// </summary>
        /// <param name="movementTarget">The position which this character should move towards.</param>
        [Command]
        public void CmdSendCharacterInput(Vector3 movementTarget)
        {
            // SECURITY: reject non-finite positions sent by a malformed/malicious client
            // before they reach the NavMesh/physics layer.
            if (!IsFiniteVector(movementTarget))
            {
                return;
            }

            if ((MatchInputFrozen || m_Extracted) && !IsNpc)
            {
                return;
            }

            if (LifeState == LifeState.Alive && !m_Movement.IsPerformingForcedMovement())
            {
                // if we're currently playing an interruptible action, interrupt it!
                if (m_ServerActionPlayer.GetActiveActionInfo(out ActionRequestData data))
                {
                    if (GameDataSource.Instance.TryGetActionPrototypeByID(data.ActionID, out var proto)
                        && proto.InterruptedByMovement)
                    {
                        m_ServerActionPlayer.ClearActions(false);
                    }
                }

                m_ServerActionPlayer.CancelRunningActionsByLogic(ActionLogic.Target, true); //clear target on move.
                m_Movement.SetMovementTarget(movementTarget);
            }
        }

        /// <summary>True if every component of <paramref name="v"/> is finite (no NaN/Infinity).</summary>
        static bool IsFiniteVector(Vector3 v)
        {
            return !(float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                     float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                     float.IsNaN(v.z) || float.IsInfinity(v.z));
        }

        /// <summary>Numero del ultimo salto. Lo que importa es que cambie.</summary>
        public byte JumpCount => m_JumpCount;

        /// <summary>Server-only: si en este momento esta corriendo (lo lee el movimiento).</summary>
        public bool IsSprinting { get; private set; }

        Stamina m_Stamina = Stamina.Full;

        bool m_WantSprint;

        float m_NextJumpAt;

        /// <summary>El jugador aprieta o suelta correr (Shift, o el joystick a fondo en el celular).</summary>
        [Command]
        public void CmdSetSprint(bool sprint)
        {
            m_WantSprint = sprint;
        }

        /// <summary>El jugador salta (barra espaciadora, o el boton en el celular).</summary>
        [Command]
        public void CmdJump()
        {
            ServerJump();
        }

        /// <summary>El cuerpo de <see cref="CmdJump"/>, por si un bot quiere saltar.</summary>
        public void ServerJump()
        {
            if (LifeState != LifeState.Alive || m_Extracted) return;
            if (MatchInputFrozen && !IsNpc) return;
            if (Time.time < m_NextJumpAt) return;

            // El salto es de verdad: el cuerpo sube, y puede caer arriba de una caja (ver
            // ServerCharacterMovement.Jump). No se puede saltar en el aire ni en un empujon.
            if (m_Movement == null || !m_Movement.Jump()) return;

            m_NextJumpAt = Time.time + MovementRules.JumpCooldown;
            m_JumpCount = (byte)(m_JumpCount + 1);
        }

        /// <summary>Server-only: avanza el aguante y publica el valor si se movio lo suficiente.</summary>
        void TickStamina()
        {
            if (IsNpc) return;

            bool moving = m_Movement != null && m_Movement.IsMoving() && !m_Movement.IsPerformingForcedMovement();
            bool alive = LifeState == LifeState.Alive && !m_Extracted;
            IsSprinting = m_Stamina.Tick(m_WantSprint && alive, moving && alive, Time.deltaTime, Time.time,
                MovementRules.StaminaSeconds(CharacterType) * WardrobeBonus.Stamina);

            // Cada escritura de un SyncVar viaja a todos: se manda de a pasos de ~2%, y siempre
            // los extremos, para que la barra llegue a vaciarse y a llenarse del todo.
            byte value = (byte)Mathf.RoundToInt(m_Stamina.Value * 255f);
            if (value != m_StaminaSync && (Mathf.Abs(value - m_StaminaSync) >= 5 || value == 0 || value == 255))
            {
                m_StaminaSync = value;
            }
        }

        /// <summary>
        /// RPC for continuous directional movement (WASD / mobile joystick). Unlike
        /// click-to-move this does NOT clear the current target, so the continuous
        /// auto-lock survives while the player walks around. Pass Vector3.zero to stop.
        /// </summary>
        /// <param name="worldDirection">Desired movement direction in world space.</param>
        [Command]
        public void CmdSetMovementDirection(Vector3 worldDirection)
        {
            ServerSetMovementDirection(worldDirection);
        }

        /// <summary>
        /// The body of <see cref="CmdSetMovementDirection"/>, callable directly on the server.
        /// A bot has no client to send the Command from, so it steers through here — which means
        /// bots and players go through byte-for-byte the same movement rules (freeze on match end,
        /// forced-movement guard, interrupting an interruptible action). See ServerBotManager.
        /// </summary>
        public void ServerSetMovementDirection(Vector3 worldDirection)
        {
            // SECURITY: reject non-finite directions from a malformed/malicious client.
            if (!IsFiniteVector(worldDirection))
            {
                return;
            }

            if (LifeState != LifeState.Alive)
            {
                return;
            }

            if ((MatchInputFrozen || m_Extracted) && !IsNpc)
            {
                m_Movement.SetMovementDirection(Vector3.zero);
                return;
            }

            // A zero direction is a "stop" and must ALWAYS get through. It used to be dropped
            // along with everything else while a forced move (knockback / charge) was running,
            // and since the client only sends the stop once, the character kept running for
            // ever afterwards. SetMovementDirection(zero) only cancels directional movement,
            // so it can't stomp the knockback or charge that's in progress.
            bool isStopRequest = worldDirection.sqrMagnitude < 0.0001f;

            if (!isStopRequest && m_Movement.IsPerformingForcedMovement())
            {
                return;
            }

            if (!isStopRequest)
            {
                // moving interrupts an interruptible action (same rule as click-move)
                if (m_ServerActionPlayer.GetActiveActionInfo(out ActionRequestData data))
                {
                    if (GameDataSource.Instance.TryGetActionPrototypeByID(data.ActionID, out var proto)
                        && proto.InterruptedByMovement)
                    {
                        m_ServerActionPlayer.ClearActions(false);
                    }
                }
            }

            m_Movement.SetMovementDirection(worldDirection);
        }

        /// <summary>
        /// Where the owning client is currently aiming, in world space, flattened and normalized.
        /// Zero until the client has sent one.
        ///
        /// <para>Most attacks carry their own <c>Data.Direction</c>, captured when the action was
        /// requested, and that is what they should use. This is the fallback for the ones that
        /// can't: a charged shot is aimed when the button is *released*, up to a second after the
        /// action started, and <c>ChargedActionInput</c> has no way to amend the request it already
        /// sent. Reading the live aim at launch time is what stops the charged shot from flying
        /// wherever the player happened to be walking.</para>
        /// </summary>
        public Vector3 AimDirection { get; private set; }

        /// <summary>
        /// Streamed by <c>ClientInputSender</c> while the player aims. Cheap and idempotent: it
        /// only records the direction, it never moves or turns the character. Turning is still
        /// driven by the actions themselves (see <c>ServerCharacterMovement.LockFacing</c>).
        /// </summary>
        [Command]
        public void CmdSetAimDirection(Vector3 worldDirection)
        {
            ServerSetAimDirection(worldDirection);
        }

        /// <summary>
        /// The body of <see cref="CmdSetAimDirection"/>, callable directly on the server so a bot
        /// can aim the same way a player does. See ServerBotManager.
        /// </summary>
        public void ServerSetAimDirection(Vector3 worldDirection)
        {
            // SECURITY: reject non-finite directions from a malformed/malicious client.
            if (!IsFiniteVector(worldDirection))
            {
                return;
            }

            // La mira completa (con inclinacion), para los tiros que salen sin direccion propia.
            if (worldDirection.sqrMagnitude > 0.0001f) AimDirection3D = worldDirection.normalized;

            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0001f)
            {
                return;
            }

            AimDirection = worldDirection.normalized;
        }

        /// <summary>La ultima mira que mando el cliente, con su inclinacion (arriba o abajo).</summary>
        public Vector3 AimDirection3D { get; private set; }

        /// <summary>
        /// Hacia donde sale un tiro o un poder lanzado: para donde mira (ver
        /// <see cref="ResolveAimDirection"/>), con la inclinacion que pidio la mira, y con un
        /// desvio al azar si se esta moviendo. Quieto, exacto.
        /// </summary>
        public Vector3 ResolveShotDirection(Vector3 requestedDirection)
        {
            var flat = ResolveAimDirection(requestedDirection);
            var source = requestedDirection.sqrMagnitude > 0.0001f ? requestedDirection : AimDirection3D;
            var dir = WeaponRules.WithPitch(flat, source);

            float spread = WeaponRules.Spread(m_Movement != null && m_Movement.IsMoving());
            if (spread > 0f)
            {
                var yaw = Quaternion.AngleAxis(UnityEngine.Random.Range(-spread, spread), Vector3.up);
                var side = Vector3.Cross(Vector3.up, dir);
                var pitch = side.sqrMagnitude > 1e-4f
                    ? Quaternion.AngleAxis(UnityEngine.Random.Range(-spread, spread) * 0.5f, side.normalized)
                    : Quaternion.identity;
                dir = (yaw * pitch * dir).normalized;
            }

            return dir;
        }

        /// <summary>
        /// The direction an action should fire along: what the request carried, else the live aim,
        /// else wherever we're facing. Keeps the fallback order in one place so every action agrees.
        /// </summary>
        public Vector3 ResolveAimDirection(Vector3 requestedDirection)
        {
            requestedDirection.y = 0f;
            if (requestedDirection.sqrMagnitude > 0.0001f)
            {
                return requestedDirection.normalized;
            }

            if (AimDirection.sqrMagnitude > 0.0001f)
            {
                return AimDirection;
            }

            Vector3 forward = physicsWrapper.Transform.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }
    }
}
