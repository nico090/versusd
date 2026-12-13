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
    // Pedir, jugar y frenar acciones; avisos de cooldown y de golpe al cliente.
    public partial class ServerCharacter
    {
        // ACTION SYSTEM

        /// <summary>
        /// Client->Server RPC that sends a request to play an action.
        /// </summary>
        /// <summary>
        /// Fired client-side (owning client only) when one of this character's actions goes on
        /// cooldown, so UI (the action bar) can show it. See <see cref="NotifyActionCooldownStarted"/>.
        /// </summary>
        public event Action<ActionID, float> ActionCooldownStarted;

        /// <summary>
        /// Server-only: tells the owning client that the given action just started its cooldown,
        /// so its UI can animate the remaining time. Called from <see cref="ServerActionPlayer"/>.
        /// </summary>
        public void NotifyActionCooldownStarted(ActionID actionID, float duration)
        {
            TargetActionCooldownStarted(actionID, duration);
        }

        [TargetRpc]
        void TargetActionCooldownStarted(ActionID actionID, float duration)
        {
            ActionCooldownStarted?.Invoke(actionID, duration);
        }

        /// <summary>
        /// Cliente duenio: le pego a alguien (true si lo tumbo). Para la marca de impacto de la
        /// mira. Lo dispara <see cref="ReceiveHP"/> en el servidor, con el mismo camino que el
        /// enfriamiento (anda tambien con los bots, que tienen conexion falsa).
        /// </summary>
        public event Action<bool> HitConfirmed;

        [TargetRpc]
        void TargetHitConfirmed(bool lethal)
        {
            HitConfirmed?.Invoke(lethal);
        }

        /// <param name="data">Data about which action to play and its associated details. </param>
        [Command]
        public void CmdPlayAction(ActionRequestData data)
        {
            ServerPlayAction(data);
        }

        /// <summary>
        /// The body of <see cref="CmdPlayAction"/>, callable directly on the server. Bots request
        /// their attacks through here rather than through <see cref="PlayAction"/> so that they are
        /// bound by the same rules a player is: the match-end freeze, the "attacking drops spawn
        /// protection" rule, and the stealth-cancelling gameplay activity. See ServerBotManager.
        /// </summary>
        public void ServerPlayAction(ActionRequestData data)
        {
            // SECURITY: data.ActionID comes straight from the client. Look it up via the
            // bounds-checked Try* helper — GetActionPrototypeByID indexes a List directly,
            // so a malformed/out-of-range ActionID would throw on the server thread and
            // crash the headless dedicated server (DoS for the whole match).
            if (!GameDataSource.Instance.TryGetActionPrototypeByID(data.ActionID, out var actionPrototype))
            {
                return;
            }

            if ((MatchInputFrozen || m_Extracted) && !IsNpc)
            {
                return;
            }

            ActionRequestData data1 = data;
            if (!actionPrototype.Config.IsFriendly)
            {
                // notify running actions that we're using a new attack. (e.g. so Stealth can cancel itself)
                ActionPlayer.OnGameplayActivity(Action.GameplayActivity.UsingAttackAction);

                // Attacking gives up spawn protection. Otherwise the 2s post-respawn shield turns
                // into 2s of free damage, which is exactly the abuse it was meant to prevent.
                CancelInvulnerability();
            }

            PlayAction(ref data1);
        }

        // UTILITY AND SPECIAL-PURPOSE RPCs

        /// <summary>
        /// Called on server when the character's client decides they have stopped "charging up" an attack.
        /// </summary>
        [Command]
        public void CmdStopChargingUp()
        {
            ServerStopChargingUp();
        }

        /// <summary>
        /// The body of <see cref="CmdStopChargingUp"/>, callable directly on the server. Lets a bot
        /// release a charged shot early (for a weaker projectile) instead of always holding it to
        /// full charge, which is what a human actually does under pressure.
        /// </summary>
        public void ServerStopChargingUp()
        {
            m_ServerActionPlayer.OnGameplayActivity(Action.GameplayActivity.StoppedChargingUp);
        }

        /// <summary>
        /// Play a sequence of actions!
        /// </summary>
        public void PlayAction(ref ActionRequestData action)
        {
            //the character needs to be alive in order to be able to play actions
            if (LifeState == LifeState.Alive && !m_Movement.IsPerformingForcedMovement())
            {
                if (action.CancelMovement)
                {
                    m_Movement.CancelMove();
                }

                m_ServerActionPlayer.PlayAction(ref action);
            }
        }
    }
}
