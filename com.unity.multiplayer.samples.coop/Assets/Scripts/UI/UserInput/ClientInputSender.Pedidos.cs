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
    // Armar y mandar el pedido de una accion: a quien, hacia donde y si es un aliado.
    public partial class ClientInputSender
    {
        // Deliberately takes no SkillTriggerStyle. It used to, and used it to pick a different
        // targeting rule per trigger — that is exactly the inconsistency this rework removes.
        void PerformSkill(ActionID actionID, ulong targetId = 0)
        {
            var actionProto = GameDataSource.Instance.GetActionPrototypeByID(actionID);

            // Self-targeted support skills (e.g. the Mage's Healing Touch): always cast on
            // ourselves, with no targeting and no movement, no matter what's selected or under
            // the cursor. Gated to friendly Melee so only the self-heal takes this path
            // (Revive/Emote are friendly too but use their own logics).
            if (actionProto.Config.IsFriendly && actionProto.Config.Logic == ActionLogic.Melee)
            {
                var selfData = new ActionRequestData
                {
                    ActionID = actionID,
                    ShouldClose = false,
                    CancelMovement = true,
                };
                SendInput(selfData);
                return;
            }

            // One aim, whatever pressed the button. A skill fired with the left mouse button, the
            // "1" key or the action-bar button now resolves identically — the three used to pick
            // their target three different ways, so the same power aimed differently depending on
            // how you asked for it, which is the kind of thing a player feels but can't name.
            Vector3 aimPoint = GetAimPoint();
            var target = ResolveTarget(actionProto.Config.Logic, targetId, GetAimDirection());

            var data = new ActionRequestData { ActionID = actionID };

            if (target != null)
            {
                ulong targetNetObjId = (ulong)(uint)target.netId;

                // Co-op only: the basic attack on a downed ally becomes a Revive. In PvP other
                // players are enemies, so Skill1 stays an attack.
                if (!GameDataSource.IsPvPMode
                    && actionID == CharacterClass.Skill1.ActionID
                    && target.TryGetComponent<ServerCharacter>(out var targetCharacter)
                    && !targetCharacter.IsNpc
                    && targetCharacter.LifeState == LifeState.Fainted)
                {
                    actionID = GameDataSource.Instance.ReviveActionPrototype.ActionID;
                }

                data.ActionID = actionID;
                data.TargetIds = new[] { targetNetObjId };

                // Aim at the foe the assist chose rather than the raw aim point. That correction
                // is the entire job of the assist, and it keeps Direction agreeing with the target
                // we just declared.
                aimPoint = PhysicsWrapper.TryGetPhysicsWrapper(targetNetObjId, out var movementContainer)
                    ? movementContainer.Transform.position
                    : target.transform.position;

                m_LastSentMove = Time.time + k_TargetMoveTimeout;
            }
            else if (actionProto.IsGeneralTargetAction)
            {
                // A Target action with nothing to target only clears the reticle — there is no
                // meaningful positional version of it to send.
                SendInput(new ActionRequestData { ActionID = actionID, ShouldQueue = false });
                return;
            }

            PopulateSkillRequest(aimPoint, actionID, ref data);
            SendInput(data);
        }

        /// <summary>
        /// Who this skill is aimed at: an explicitly named target (the action bar can supply one),
        /// otherwise — for offensive skills — whatever the aim assist picks from the current aim.
        /// Skills cast on a thing rather than in a direction (Revive, Pick Up) fall back to the
        /// reticle's current target.
        ///
        /// <para>Deliberately takes no trigger style. Which button was pressed used to change the
        /// answer, and that inconsistency is what this rework exists to remove.</para>
        /// </summary>
        NetworkIdentity ResolveTarget(ActionLogic logic, ulong requestedTargetId, Vector3 aimDirection)
        {
            NetworkIdentity target;

            if (requestedTargetId != 0)
            {
                target = NetworkIdentityUtils.FindByNetId((uint)requestedTargetId);
            }
            else if (IsOffensive(logic))
            {
                // Sin autoseleccion: un ataque sale hacia la mira y nada mas. El asistente elegia
                // un rival en un cono de 12° y giraba el golpe hacia el, y eso se sentia como que
                // el personaje no doblaba para donde uno queria.
                target = null;
            }
            else
            {
                target = NetworkIdentityUtils.FindByNetId((uint)m_ServerCharacter.TargetId);
            }

            if (target == null) return null;
            return ActionUtils.IsValidTarget((ulong)(uint)target.netId) ? target : null;
        }

        NetworkGameState m_GameStateForTeams;

        bool IsTeammate(ServerCharacter candidate)
        {
            if (candidate.IsNpc) return false;
            if (m_GameStateForTeams == null) m_GameStateForTeams = FindAnyObjectByType<NetworkGameState>();
            return m_GameStateForTeams != null && m_GameStateForTeams.IsTeamMode
                && m_GameStateForTeams.AreTeammates(m_ServerCharacter, candidate);
        }

        static bool IsOffensive(ActionLogic logic) =>
            logic == ActionLogic.Melee || logic == ActionLogic.LaunchProjectile
            || logic == ActionLogic.RangedFXTargeted || logic == ActionLogic.DashAttack
            || logic == ActionLogic.MeteorStrike || logic == ActionLogic.Firearm;

        // SpinAttack and FrostNova are deliberately absent: they are centred on the caster, so
        // there is no foe for the aim assist to resolve and asking it for one would only move the
        // reticle for no reason.

        void PopulateSkillRequest(Vector3 hitPoint, ActionID actionID, ref ActionRequestData resultData)
        {
            resultData.ActionID = actionID;
            var actionConfig = GameDataSource.Instance.GetActionPrototypeByID(actionID).Config;
            resultData.ShouldClose = true;

            Vector3 offset = hitPoint - m_PhysicsWrapper.Transform.position;
            offset.y = 0;
            float directionLength = offset.magnitude;
            Vector3 direction = 1.0f <= directionLength ? (offset / directionLength) : m_PhysicsWrapper.Transform.forward;

            switch (actionConfig.Logic)
            {
                case ActionLogic.LaunchProjectile:
                    // Hacia lo que esta bajo la mira, tambien para arriba o para abajo.
                    resultData.Direction = AimDirection3D(direction);
                    resultData.ShouldClose = false;
                    return;
                case ActionLogic.Melee:
                    // Sin acercarse solo. Con ShouldClose el servidor metia una persecucion delante
                    // del golpe y le sacaba el movimiento al jugador: si el asistente de mira habia
                    // elegido a alguien lejos, el personaje caminaba solo hacia el; y como caminar
                    // corta la persecucion (es interrumpible) y con ella el golpe, pegar mientras se
                    // movia no salia nunca. Ahora el golpe sale hacia la mira, donde este.
                    resultData.Direction = direction;
                    resultData.ShouldClose = false;
                    return;
                case ActionLogic.Target:
                    resultData.ShouldClose = false;
                    return;
                case ActionLogic.Emote:
                    resultData.CancelMovement = true;
                    return;
                case ActionLogic.RangedFXTargeted:
                    resultData.Position = hitPoint;
                    return;
                case ActionLogic.DashAttack:
                    resultData.Position = hitPoint;
                    // ShouldClose off. Left on — it defaults to true at the top of this method —
                    // the server synthesises a Chase action in front of the dash and hands it the
                    // movement, so pressing dash while running stopped the player and walked them
                    // to the target instead. Which is absurd for the one ability whose entire job
                    // is closing distance: it was queueing a slower version of itself first.
                    resultData.ShouldClose = false;
                    return;
                case ActionLogic.PickUp:
                    resultData.CancelMovement = true;
                    resultData.ShouldQueue = false;
                    return;
                case ActionLogic.SpinAttack:
                case ActionLogic.FrostNova:
                    // Centred on the caster: there is nothing to aim and nobody to close on.
                    // Direction is still filled in so the client visualisation has something
                    // sensible to orient the effect by.
                    resultData.Direction = direction;
                    resultData.ShouldClose = false;
                    return;
                case ActionLogic.Firearm:
                    // Sale hacia la mira, sin acercarse a nadie: la ventaja del arma es la distancia.
                    // Con la camara al hombro, tambien para arriba o para abajo: hacia lo que esta
                    // bajo la mira (un techo, uno arriba de un contenedor, uno abajo).
                    resultData.Direction = AimDirection3D(direction);
                    resultData.ShouldClose = false;
                    return;
                case ActionLogic.MeteorStrike:
                    // Lands on a spot, like the other ground-targeted powers. ShouldClose stays
                    // off — the whole point is that the Mage calls it down from where they are.
                    resultData.Position = hitPoint;
                    resultData.Direction = direction;
                    resultData.ShouldClose = false;
                    return;
            }
        }

        public void RequestAction(ActionID actionID, SkillTriggerStyle triggerStyle, ulong targetId = 0,
            InputAction sourceButton = null)
        {
            Assert.IsNotNull(GameDataSource.Instance.GetActionPrototypeByID(actionID),
                $"Action {actionID} must be in GameDataSource prototypes!");

            if (!IsReleaseStyle(triggerStyle))
            {
                LocalActionRequested?.Invoke(actionID);
            }

            if (m_ActionRequestCount < m_ActionRequests.Length)
            {
                m_ActionRequests[m_ActionRequestCount].RequestedActionID = actionID;
                m_ActionRequests[m_ActionRequestCount].TriggerStyle = triggerStyle;
                m_ActionRequests[m_ActionRequestCount].TargetId = targetId;
                // Always assigned: the array is reused, so a stale button from an earlier request
                // would otherwise be inherited by a keyboard or UI one.
                m_ActionRequests[m_ActionRequestCount].SourceButton = sourceButton;
                m_ActionRequestCount++;
            }
        }
    }
}
