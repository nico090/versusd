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
    // Apuntado: punto bajo el cursor o la mira, ayuda de apuntado y linea de fuego.
    public partial class ClientInputSender
    {
        // How far out a purely directional aim (touch drag, gamepad stick) is treated as pointing,
        // in metres. Only matters for skills that land at a point rather than fly along a
        // direction — an AoE's ground zero, a dash's destination.
        const float k_AimProjectionDistance = 12f;

        // Dedicated buffer for the cursor ground-raycast. The aim is read several times a frame
        // (reticle, aim stream, firing), so it gets its own scratch rather than sharing one with
        // whatever the caller is in the middle of using.
        readonly RaycastHit[] m_AimRayHits = new RaycastHit[4];

        /// <summary>
        /// The world point the player is aiming at, on the ground plane. Together with
        /// <see cref="GetAimDirection"/> this is the only place the aim is decided; every skill,
        /// however it was triggered, resolves from here.
        ///
        /// <para>Order of authority, and it is deliberately the same list, in the same order, as
        /// <see cref="GetAimDirection"/>: a touch aim (a drag out of a skill button) wins, since it
        /// only exists while the player is deliberately aiming; then a gamepad's right stick; then
        /// the mouse cursor, but only while it is still fresh; then where the character is
        /// running; and finally straight ahead.</para>
        ///
        /// <para><b>The two must not disagree.</b> They did: the direction was taught to fall back
        /// on the run direction and this was left on the old list, so a skill would be aimed
        /// forwards and land behind. Point-targeted powers are where that shows worst — the dash
        /// took its destination from here, so it would compute a spot at the player's feet and
        /// appear not to fire at all.</para>
        /// </summary>
        Vector3 GetAimPoint()
        {
            Vector3 pos = m_PhysicsWrapper.Transform.position;

            if (TryGetTouchAimDirection(out var touchDir))
                return pos + touchDir * k_AimProjectionDistance;

            if (TryGetGamepadAimDirection(out var padDir))
                return pos + padDir * k_AimProjectionDistance;

            // Camara al hombro: donde apunta la cruz del centro de la pantalla.
            if (TryGetCrosshairPoint(out var crosshairPoint))
                return crosshairPoint;

            // The cursor gives a real distance, not just a bearing, so use the point itself —
            // but only while the player has been moving it. A cursor left behind during a chase
            // points backwards, and for a dash that means dashing away from what you are chasing.
            if (CursorIsFresh() && TryGetCursorGroundPoint(out var cursorPoint))
                return cursorPoint;

            if (TryGetMoveDirection(out var moveDir))
                return pos + moveDir * k_AimProjectionDistance;

            return pos + FlatForward() * k_AimProjectionDistance;
        }

        /// <summary>
        /// The direction the player is aiming, flattened and normalized. Never zero.
        /// </summary>
        Vector3 GetAimDirection()
        {
            if (TryGetTouchAimDirection(out var touchDir)) return touchDir;
            if (TryGetGamepadAimDirection(out var padDir)) return padDir;

            if (TryGetCrosshairPoint(out var crosshairPoint))
            {
                Vector3 toCrosshair = crosshairPoint - m_PhysicsWrapper.Transform.position;
                toCrosshair.y = 0f;
                if (toCrosshair.sqrMagnitude > 0.001f) return toCrosshair.normalized;
            }

            // A cursor the player has not touched in a while is not an aim, it is a leftover.
            // Chasing somebody with WASD, the character runs PAST the place the mouse is still
            // pointing at, so the direction to the cursor flips round and the attack comes out
            // backwards — and it reads as the aim assist picking an enemy behind you, when the
            // assist is faithfully searching a cone that was already facing the wrong way.
            if (CursorIsFresh() && TryGetCursorGroundPoint(out var cursorPoint))
            {
                Vector3 toCursor = cursorPoint - m_PhysicsWrapper.Transform.position;
                toCursor.y = 0f;
                if (toCursor.sqrMagnitude > 0.001f) return toCursor.normalized;
            }

            // Where the player is running, ahead of where the character happens to be pointing.
            //
            // This is what phones fall through to, and it is the same bug wearing different
            // clothes. There is no cursor on a phone, so the aim used to end at FlatForward — the
            // character's facing — which is owned by the SERVER and therefore arrives late. Turn
            // hard while chasing someone and the client is still holding the facing from before
            // the turn, so the swing goes out along it. The joystick, unlike the facing, is read
            // locally and is never stale: it is what the player is asking for right now.
            if (TryGetMoveDirection(out var moveDir))
            {
                return moveDir;
            }

            return FlatForward();
        }

        /// <summary>Screen position of the pointer last frame, to notice that it moved.</summary>
        Vector2 m_LastPointerPosition;

        float m_LastPointerMoveTime = -999f;

        /// <summary>
        /// How long a still mouse keeps owning the aim.
        /// </summary>
        /// <remarks>
        /// Long enough that aiming somewhere and holding it is respected — that is a deliberate
        /// act and must never be overridden — and short enough that it has expired by the time a
        /// chase has carried the player past their own cursor.
        /// </remarks>
        const float k_CursorFreshSeconds = 1.2f;

        /// <summary>Pixels of movement that count as the player re-aiming.</summary>
        const float k_PointerMoveThreshold = 6f;

        bool CursorIsFresh()
        {
            if (m_PointAction == null || m_PointAction.action == null)
            {
                return false;
            }

            var position = m_PointAction.action.ReadValue<Vector2>();
            if ((position - m_LastPointerPosition).sqrMagnitude
                > k_PointerMoveThreshold * k_PointerMoveThreshold)
            {
                m_LastPointerPosition = position;
                m_LastPointerMoveTime = Time.time;
            }

            return Time.time - m_LastPointerMoveTime < k_CursorFreshSeconds;
        }

        Vector3 FlatForward()
        {
            Vector3 forward = m_PhysicsWrapper.Transform.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
        }

        readonly RaycastHit[] m_CrosshairHits = new RaycastHit[8];

        int m_CrosshairMask = -1;

        /// <summary>Hasta donde llega la mira de la camara al hombro, en metros.</summary>
        const float k_CrosshairRange = 40f;

        /// <summary>
        /// Con la camara al hombro: el punto del mundo bajo la cruz del centro. Pega en el piso,
        /// en una pared o en un personaje (nunca en el propio); si mira al cielo, se toma el punto
        /// del rayo a la altura del personaje, o el alcance maximo hacia adelante.
        /// </summary>
        bool TryGetCrosshairPoint(out Vector3 point)
        {
            point = default;
            if (!ShoulderCamera.Active) return false;

            if (m_CrosshairMask == -1) m_CrosshairMask = LayerMask.GetMask("Ground", "Environment", "PCs", "NPCs", "Default");
            var ray = ShoulderCamera.AimRay;
            Vector3 pos = m_PhysicsWrapper.Transform.position;

            int count = Physics.RaycastNonAlloc(ray, m_CrosshairHits, k_CrosshairRange + 10f, m_CrosshairMask,
                QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = m_CrosshairHits[i];
                // Lo que queda entre la camara y el personaje no cuenta, y el personaje propio tampoco.
                if (hit.transform.IsChildOf(transform)) continue;
                var self = hit.transform.GetComponentInParent<ServerCharacter>();
                if (self == m_ServerCharacter) continue;
                if (Vector3.Dot(hit.point - pos, ray.direction) < 0f) continue;
                if (hit.distance < best)
                {
                    best = hit.distance;
                    point = hit.point;
                }
            }

            if (best < float.MaxValue) return true;

            var plane = new Plane(Vector3.up, pos);
            if (plane.Raycast(ray, out float enter) && enter < k_CrosshairRange + 10f)
            {
                point = ray.GetPoint(enter);
                return true;
            }

            var flat = ray.direction;
            flat.y = 0f;
            point = pos + (flat.sqrMagnitude > 0.001f ? flat.normalized : FlatForward()) * k_CrosshairRange;
            return true;
        }

        /// <summary>Where the mouse cursor meets the ground, if there is a mouse and it hit.</summary>
        bool TryGetCursorGroundPoint(out Vector3 point)
        {
            point = default;
            if (m_MainCamera == null || Mouse.current == null) return false;

            var ray = m_MainCamera.ScreenPointToRay(m_PointAction.action.ReadValue<Vector2>());
            if (Physics.RaycastNonAlloc(ray, m_AimRayHits, k_MouseInputRaycastDistance, m_GroundLayerMask) <= 0)
                return false;

            point = m_AimRayHits[0].point;
            return true;
        }

        /// <summary>
        /// The touch aim, set while the player drags out of a skill button. This is the only way to
        /// aim on a phone — before it existed, touch players aimed with their body and simply could
        /// not re-aim while standing still.
        /// </summary>
        bool TryGetTouchAimDirection(out Vector3 direction)
        {
            if (TouchSkillAim.IsAiming)
            {
                direction = TouchSkillAim.WorldDirection;
                if (direction.sqrMagnitude > 0.001f) return true;
            }

            direction = default;
            return false;
        }

        /// <summary>Right stick, in the camera's basis so "up" is away from the camera.</summary>
        bool TryGetGamepadAimDirection(out Vector3 direction)
        {
            direction = default;

            var gamepad = Gamepad.current;
            if (gamepad == null) return false;

            Vector2 stick = gamepad.rightStick.ReadValue();
            if (stick.sqrMagnitude < k_GamepadAimDeadzoneSqr) return false;

            direction = CameraRelativeMove(stick);
            return direction.sqrMagnitude > 0.001f;
        }

        const float k_GamepadAimDeadzoneSqr = 0.08f;

        void UpdateAimTarget()
        {
            if (Time.time - m_LastAimTargetUpdate < k_AimTargetInterval) return;
            m_LastAimTargetUpdate = Time.time;

            // Sin autoseleccion: lo unico que queda es saber si hay un rival justo bajo la mira,
            // para ponerla roja. No se traba en nadie ni corrige el tiro.
            m_LocalAssistTarget = FoeUnderCrosshair();
            const ulong bestNetId = 0;

            // Compare against what we last *sent*, not only against the SyncVar: the SyncVar takes
            // a round-trip to reflect the change, so against a remote server this would otherwise
            // resend the same pick every tick until the confirmation arrived.
            if (bestNetId == m_LastSentTargetId || bestNetId == m_ServerCharacter.TargetId) return;
            m_LastSentTargetId = bestNetId;

            // Con la autoseleccion afuera esto solo limpia el objetivo del servidor si quedo alguno
            // (de antes, o de un poder que lo marco): nadie queda trabado.
            SendInput(new ActionRequestData
            {
                ActionID = GameDataSource.Instance.GeneralTargetActionPrototype.ActionID,
                TargetIds = bestNetId != 0 ? new[] { bestNetId } : null,
                ShouldQueue = false,
            });
        }

        /// <summary>
        /// Streams the aim direction to the server, rate-limited and skipped while it barely moves.
        /// Only actions that are aimed at *release* rather than at request need it — the Archer's
        /// charged shot, which is held for up to a second after its request was sent and so has no
        /// usable direction of its own. See <c>ServerCharacter.AimDirection</c>.
        /// </summary>
        void SendAimDirection()
        {
            if (Time.time - m_LastSentAimTime < k_AimSendRateSeconds) return;

            // Con inclinacion: el tiro cargado sale con la mira del momento, arriba o abajo.
            Vector3 aim = AimDirection3D(GetAimDirection());
            if (m_LastSentAimDirection != Vector3.zero &&
                Vector3.Angle(m_LastSentAimDirection, aim) < k_AimSendMinDegrees)
            {
                return;
            }

            m_LastSentAimTime = Time.time;
            m_LastSentAimDirection = aim;
            m_ServerCharacter.CmdSetAimDirection(aim);
        }

        /// <summary>
        /// Picks the foe most aligned with <paramref name="aimDir"/>, within the tight
        /// <see cref="k_AimAssistMaxAngle"/> cone and with clear line of fire. Returns false when
        /// nothing qualifies, so the caller fires exactly where the player pointed.
        ///
        /// <para>This is now the <i>only</i> targeting in the game. It both draws the reticle and
        /// corrects the shot, which is what keeps the two honest.</para>
        /// </summary>
        /// <summary>
        /// El rival que esta justo debajo de la mira (el rayo de la camara al hombro), o null.
        /// Solo para pintar la mira: no elige objetivo ni cambia hacia donde sale nada.
        /// </summary>
        /// <summary>
        /// La direccion del tiro en 3D: desde la altura del arma hasta lo que esta bajo la mira.
        /// Sin camara al hombro (o sin nada bajo la mira) es la plana de siempre.
        /// </summary>
        Vector3 AimDirection3D(Vector3 flat)
        {
            if (!ShoulderCamera.Active) return flat;
            var ray = ShoulderCamera.AimRay;
            int mask = LayerMask.GetMask("PCs", "NPCs", "Environment", "Ground", "Default");
            Vector3 aimPoint = ray.origin + ray.direction * 60f;
            var hits = Physics.RaycastAll(ray, 60f, mask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (var hit in hits)
            {
                // Lo propio no cuenta: la camara esta atras del personaje y el rayo lo cruza.
                if (hit.collider.transform.root == transform.root) continue;
                if (hit.distance < best) { best = hit.distance; aimPoint = hit.point; }
            }

            var muzzle = transform.position + Vector3.up * VersusD.Gameplay.Actions.FirearmAction.MuzzleHeight;
            var dir = aimPoint - muzzle;
            return dir.sqrMagnitude > 0.01f ? dir.normalized : flat;
        }

        ServerCharacter FoeUnderCrosshair()
        {
            if (!ShoulderCamera.Active) return null;
            if (!Physics.Raycast(ShoulderCamera.AimRay, out var hit, k_AimAssistRange + 15f, m_AimCandidateMask,
                    QueryTriggerInteraction.Collide))
            {
                return null;
            }

            var candidate = hit.collider.GetComponentInParent<ServerCharacter>();
            if (candidate == null || candidate == m_ServerCharacter) return null;
            if (candidate.LifeState != LifeState.Alive) return null;
            if (!candidate.IsNpc && !GameDataSource.IsPvPMode) return null;
            return IsTeammate(candidate) ? null : candidate;
        }

        bool TryGetAimAssistTarget(Vector3 aimDir, out NetworkIdentity foe)
        {
            foe = null;

            Vector3 myPos = m_PhysicsWrapper.Transform.position;
            aimDir.y = 0f;
            if (aimDir.sqrMagnitude < 0.001f) return false;
            aimDir.Normalize();

            ulong myNetId = m_ServerCharacter.NetworkObjectId;
            int numHits = Physics.OverlapSphereNonAlloc(myPos, k_AimAssistRange, m_AimCandidateHits, m_AimCandidateMask);

            // Mouse only: the cursor's actual ground point, for point-based scoring. Touch and
            // gamepad aim are bearings — there is no point to be near — so they stay pure-angle.
            Vector3 cursorPoint = default;
            bool hasCursor = !TryGetTouchAimDirection(out _)
                             && !TryGetGamepadAimDirection(out _)
                             && TryGetCursorGroundPoint(out cursorPoint);

            ServerCharacter best = null;
            // Scored on angle plus, with a mouse, distance from the cursor — minus a bonus for
            // foe players so they beat the imps milling around them, minus a stickiness bonus for
            // the current target so the lock doesn't flicker between two similar candidates. The
            // cone test still uses the raw angle, so the bonuses only reorder candidates that
            // were all going to be acceptable anyway.
            float bestScore = float.MaxValue;
            for (int i = 0; i < numHits; i++)
            {
                var candidate = m_AimCandidateHits[i].GetComponentInParent<ServerCharacter>();
                if (candidate == null) continue;
                if ((ulong)(uint)candidate.netId == myNetId) continue;
                if (candidate.LifeState != LifeState.Alive) continue;
                if (!candidate.IsNpc && !GameDataSource.IsPvPMode) continue;
                // Por equipos la mira no se traba en un compañero: no le haria daño.
                if (IsTeammate(candidate)) continue;
                if (candidate.physicsWrapper == null) continue;

                Vector3 foePos = candidate.physicsWrapper.Transform.position;
                Vector3 toFoe = foePos - myPos;
                toFoe.y = 0f;
                float dist = toFoe.magnitude;
                if (dist < 0.01f) continue;

                float cursorDist = float.MaxValue;
                bool hovered = false;
                if (hasCursor)
                {
                    Vector3 cursorToFoe = foePos - cursorPoint;
                    cursorToFoe.y = 0f;
                    cursorDist = cursorToFoe.magnitude;
                    hovered = cursorDist <= k_CursorSnapRadius;
                }

                float angle = Vector3.Angle(aimDir, toFoe / dist);
                // A hovered foe is exempt from the cone: the cursor sitting on somebody is the
                // least ambiguous aim a mouse can express, and in a top-down game the aim
                // direction points at the cursor anyway.
                if (!hovered && angle > k_AimAssistMaxAngle) continue;

                float score = angle;
                // Nearest-first, as a smooth ramp rather than a tie-break, so it shapes the whole
                // ordering instead of only settling exact ties.
                score += dist * k_SelfDistanceWeightDegreesPerMetre;
                if (hasCursor)
                {
                    score += Mathf.Min(cursorDist, k_AimAssistRange) * k_CursorDistanceWeightDegreesPerMetre;
                }
                if (hovered)
                {
                    // Dominates everything except another hovered foe (then the closer-to-cursor
                    // one wins through the distance term).
                    score -= 1000f;
                }
                if (!candidate.IsNpc)
                {
                    score -= k_PvPPlayerPriorityBonus;
                }
                else if (dist <= k_PointBlankRange)
                {
                    // An imp this close is the one hitting you. Preferring a player over it is
                    // correct as a default and wrong in exactly this case, so the exception is
                    // spelled out rather than left to the distance ramp to maybe win.
                    score -= k_PointBlankBonus;
                }
                if (candidate == m_LocalAssistTarget)
                {
                    score -= k_StickyTargetBonusDegrees;
                }

                if (score > bestScore) continue;             // worse than the current best

                // Don't snap through walls.
                if (!HasLineOfFire(myPos, foePos)) continue;

                bestScore = score;
                best = candidate;
            }

            if (best == null) return false;
            foe = best.netIdentity;
            return true;
        }

        /// <summary>
        /// True if nothing solid stands between us and a foe at <paramref name="foePos"/>.
        /// Characters never count as cover: the old version used a plain Linecast, which ends
        /// *inside* the target's own body, so any collider of theirs (or of ours at the start
        /// point) that happened to sit on a blocking layer reported "behind a wall" and the
        /// foe could never be locked — the main reason auto-aim onto other players failed.
        /// </summary>
        bool HasLineOfFire(Vector3 myPos, Vector3 foePos)
        {
            Vector3 eye = myPos + Vector3.up * k_AimEyeHeight;
            Vector3 foeEye = foePos + Vector3.up * k_AimEyeHeight;
            Vector3 delta = foeEye - eye;
            float dist = delta.magnitude;
            if (dist < 0.01f) return true;

            int numHits = Physics.RaycastNonAlloc(new Ray(eye, delta / dist), m_LineOfFireHits, dist,
                m_LineOfFireMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < numHits; i++)
            {
                // A body (ours, the target's, or a bystander's) is not cover.
                if (m_LineOfFireHits[i].transform.GetComponentInParent<ServerCharacter>() != null) continue;
                return false;
            }

            return true;
        }
    }
}
