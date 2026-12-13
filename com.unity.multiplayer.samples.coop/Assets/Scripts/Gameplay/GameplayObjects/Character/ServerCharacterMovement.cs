using System;
using Mirror;
using VersusD.Gameplay.Configuration;
using VersusD.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Assertions;

namespace VersusD.Gameplay.GameplayObjects.Character
{
    public enum MovementState
    {
        Idle = 0,
        PathFollowing = 1,
        Charging = 2,
        Knockback = 3,
        // Continuous directional movement driven by WASD / a mobile joystick. The
        // character moves along a world-space direction until told to stop, rather
        // than pathing to a fixed point.
        DirectMoving = 4,
    }

    /// <summary>
    /// Component responsible for moving a character on the server side based on inputs.
    /// </summary>
    /*[RequireComponent(typeof(NetworkCharacterState), typeof(NavMeshAgent), typeof(ServerCharacter)), RequireComponent(typeof(Rigidbody))]*/
    public class ServerCharacterMovement : NetworkBehaviour
    {
        [SerializeField]
        NavMeshAgent m_NavMeshAgent;

        [SerializeField]
        Rigidbody m_Rigidbody;

        private NavigationSystem m_NavigationSystem;

        private DynamicNavPath m_NavPath;

        private MovementState m_MovementState;

        MovementStatus m_PreviousState;

        [SerializeField]
        private ServerCharacter m_CharLogic;

        // when we are in charging and knockback mode, we use these additional variables
        private float m_ForcedSpeed;
        private float m_SpecialModeDurationRemaining;

        // this one is specific to knockback mode
        private Vector3 m_KnockbackVector;

        // normalized world-space direction used while in DirectMoving state
        private Vector3 m_DirectMoveDirection;

        // While a facing lock is held, PerformMovement stops turning the character to face
        // its movement. See LockFacing.
        private Vector3 m_FacingLockDirection;
        private float m_FacingLockUntil;

        // ── Fuera de la navegacion: en el aire o arriba de algo ──────────────────────────────
        // La navegacion es el piso. Un salto saca al personaje de ella (se apaga el
        // NavMeshAgent) y desde ahi lo mueve esta clase a mano, con su propia gravedad y sus
        // choques: asi puede caer arriba de una caja, caminar por arriba y caerse por el borde.
        // Vuelve a la navegacion cuando apoya en el piso. Ver JumpOffMesh y PerformOffMesh.

        /// <summary>True mientras el personaje esta fuera de la navegacion (saltando o arriba de algo).</summary>
        bool m_OffMesh;

        /// <summary>True si, fuera de la navegacion, esta apoyado en algo (no cayendo).</summary>
        bool m_Grounded = true;

        float m_VerticalSpeed;
        float m_OffMeshSince;
        int m_SolidMask;
        readonly RaycastHit[] m_CastHits = new RaycastHit[8];

        /// <summary>True mientras esta en el aire (saltando o cayendo).</summary>
        public bool IsAirborne => m_OffMesh && !m_Grounded;

        /// <summary>Seguridad: tanto tiempo en el aire es que se cayo por un agujero; se lo vuelve a poner en el piso.</summary>
        const float k_MaxAirSeconds = 4f;

        /// <summary>Margen para no quedar pegado a lo que se toca.</summary>
        const float k_Skin = 0.03f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool TeleportModeActivated { get; set; }

        const float k_CheatSpeed = 20;

        public bool SpeedCheatActivated { get; set; }
#endif

        void Awake()
        {
            // disable this NetworkBehavior until it is spawned
            enabled = false;
        }

        public override void OnStartServer()
        {
            // Only enable server component on servers
            enabled = true;
            m_SolidMask = LayerMask.GetMask("Environment", "Ground", "Default");
            m_OffMesh = false;
            m_Grounded = true;

            // On the server enable navMeshAgent and initialize
            m_NavMeshAgent.enabled = true;
            m_NavigationSystem = GameObject.FindGameObjectWithTag(NavigationSystem.NavigationSystemTag).GetComponent<NavigationSystem>();
            m_NavPath = new DynamicNavPath(m_NavMeshAgent, m_NavigationSystem);
        }

        /// <summary>
        /// Sets a movement target. We will path to this position, avoiding static obstacles.
        /// </summary>
        /// <param name="position">Position in world space to path to. </param>
        public void SetMovementTarget(Vector3 position)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (TeleportModeActivated)
            {
                Teleport(position);
                return;
            }
#endif
            Debug.Log($"[MoveDebug] SetMovementTarget({position}) agentEnabled={m_NavMeshAgent.enabled} isOnNavMesh={(m_NavMeshAgent.enabled ? m_NavMeshAgent.isOnNavMesh.ToString() : "n/a")} agentPos={transform.position} navPathNull={(m_NavPath == null)}");
            m_MovementState = MovementState.PathFollowing;
            m_NavPath.SetTargetPosition(position);
        }

        public void StartForwardCharge(float speed, float duration)
        {
            m_NavPath.Clear();
            m_MovementState = MovementState.Charging;
            m_ForcedSpeed = speed;
            m_SpecialModeDurationRemaining = duration;
        }

        public void StartKnockback(Vector3 knocker, float speed, float duration)
        {
            m_NavPath.Clear();
            // Being hit outranks an attack's facing lock: staying planted on your own aim while
            // being flung backwards reads as the character being stuck.
            m_FacingLockUntil = 0f;
            m_MovementState = MovementState.Knockback;
            m_KnockbackVector = transform.position - knocker;
            m_ForcedSpeed = speed;
            m_SpecialModeDurationRemaining = duration;
        }

        /// <summary>
        /// Follow the given transform until it is reached.
        /// </summary>
        /// <param name="followTransform">The transform to follow</param>
        public void FollowTransform(Transform followTransform)
        {
            m_MovementState = MovementState.PathFollowing;
            m_NavPath.FollowTransform(followTransform);
        }

        /// <summary>
        /// Continuously move along a world-space direction (WASD / mobile joystick).
        /// Pass a zero-length vector to stop. The direction is projected onto the
        /// horizontal plane and normalized.
        /// </summary>
        /// <param name="worldDirection">Desired movement direction in world space.</param>
        public void SetMovementDirection(Vector3 worldDirection)
        {
            worldDirection.y = 0;
            if (worldDirection.sqrMagnitude < 0.0001f)
            {
                // Releasing the stick/keys stops directional movement, but must not
                // stomp a path-follow or forced move that something else started.
                if (m_MovementState == MovementState.DirectMoving)
                {
                    CancelMove();
                }
                return;
            }

            m_NavPath.Clear();
            m_MovementState = MovementState.DirectMoving;
            m_DirectMoveDirection = worldDirection.normalized;
        }

        /// <summary>
        /// Plants the character facing a world direction for <paramref name="seconds"/>, overriding
        /// the usual "turn to face where you're walking".
        ///
        /// <para>This exists because an attack's aim and its projectile are separated in time. An
        /// action snaps the character to face <c>Data.Direction</c> in OnStart, but the projectile
        /// isn't spawned until <c>Config.ExecTimeSeconds</c> later — 0.15s for the Archer, 0.25s for
        /// the Mage, a full second for the charged shot. <see cref="PerformMovement"/> runs at 50Hz
        /// in between and used to overwrite that rotation on every tick, so a player who was walking
        /// while they fired had their shot leave along the walk direction instead of the one they
        /// aimed. Locking the facing across the exec window is what makes "the shot goes where you
        /// aimed" actually true.</para>
        ///
        /// <para>Movement itself is not blocked — you still walk, you just don't pivot.</para>
        /// </summary>
        /// <param name="worldDirection">Direction to face. Flattened; ignored if degenerate.</param>
        /// <param name="seconds">How long to hold it.</param>
        public void LockFacing(Vector3 worldDirection, float seconds)
        {
            worldDirection.y = 0;
            if (worldDirection.sqrMagnitude < 0.0001f)
            {
                return;
            }

            m_FacingLockDirection = worldDirection.normalized;
            m_FacingLockUntil = Time.time + seconds;

            // Apply at once: the caller is mid-OnStart and the shot may be resolved before the
            // next FixedUpdate ever runs.
            ApplyFacing(m_FacingLockDirection);
        }

        void ApplyFacing(Vector3 direction)
        {
            transform.rotation = Quaternion.LookRotation(direction);
            m_Rigidbody.rotation = transform.rotation;
        }

        /// <summary>
        /// Returns true if the current movement-mode is unabortable (e.g. a knockback effect)
        /// </summary>
        /// <returns></returns>
        public bool IsPerformingForcedMovement()
        {
            return m_MovementState == MovementState.Knockback || m_MovementState == MovementState.Charging;
        }

        /// <summary>
        /// Returns true if the character is actively moving, false otherwise.
        /// </summary>
        /// <returns></returns>
        public bool IsMoving()
        {
            return m_MovementState != MovementState.Idle;
        }

        /// <summary>
        /// Cancels any moves that are currently in progress.
        /// </summary>
        public void CancelMove()
        {
            if (m_NavPath != null)
            {
                m_NavPath.Clear();
            }
            m_MovementState = MovementState.Idle;
        }

        /// <summary>
        /// Instantly moves the character to a new position. NOTE: this cancels any active movement operation!
        /// This does not notify the client that the movement occurred due to teleportation, so that needs to
        /// happen in some other way, such as with the custom action visualization in DashAttackActionFX. (Without
        /// this, the clients will animate the character moving to the new destination spot, rather than instantly
        /// appearing in the new spot.)
        /// </summary>
        /// <param name="newPosition">new coordinates the character should be at</param>
        public void Teleport(Vector3 newPosition)
        {
            CancelMove();
            // Un teletransporte (reaparecer, la gambeta) siempre deja al personaje en el piso.
            ReturnToMesh();
            if (!m_NavMeshAgent.Warp(newPosition))
            {
                // warping failed! We're off the navmesh somehow. Weird... but we can still teleport
                Debug.LogWarning($"NavMeshAgent.Warp({newPosition}) failed!", gameObject);
                transform.position = newPosition;
            }

            m_Rigidbody.position = transform.position;
            m_Rigidbody.rotation = transform.rotation;
        }

        private void FixedUpdate()
        {
            if (m_OffMesh) PerformOffMesh();
            else PerformMovement();

            var currentState = GetMovementStatus(m_MovementState);
            if (m_PreviousState != currentState)
            {
                m_CharLogic.MovementStatus = currentState;
                m_PreviousState = currentState;
            }
        }

        public override void OnStopServer()
        {
            m_OffMesh = false;
            if (m_NavPath != null)
            {
                m_NavPath.Dispose();
            }
            // Disable server components when despawning
            enabled = false;
            m_NavMeshAgent.enabled = false;
        }

        private void PerformMovement()
        {
            if (m_MovementState == MovementState.Idle)
                return;

            Vector3 movementVector;

            if (m_MovementState == MovementState.Charging)
            {
                // if we're done charging, stop moving
                m_SpecialModeDurationRemaining -= Time.fixedDeltaTime;
                if (m_SpecialModeDurationRemaining <= 0)
                {
                    m_MovementState = MovementState.Idle;
                    return;
                }

                var desiredMovementAmount = m_ForcedSpeed * Time.fixedDeltaTime;
                movementVector = transform.forward * desiredMovementAmount;
            }
            else if (m_MovementState == MovementState.Knockback)
            {
                m_SpecialModeDurationRemaining -= Time.fixedDeltaTime;
                if (m_SpecialModeDurationRemaining <= 0)
                {
                    m_MovementState = MovementState.Idle;
                    return;
                }

                var desiredMovementAmount = m_ForcedSpeed * Time.fixedDeltaTime;
                movementVector = m_KnockbackVector * desiredMovementAmount;
            }
            else if (m_MovementState == MovementState.DirectMoving)
            {
                // Move straight along the requested direction; the NavMeshAgent.Move
                // below keeps us on the mesh and resolves collisions/avoidance.
                var desiredMovementAmount = GetBaseMovementSpeed() * Time.fixedDeltaTime;
                movementVector = m_DirectMoveDirection * desiredMovementAmount;
            }
            else
            {
                var desiredMovementAmount = GetBaseMovementSpeed() * Time.fixedDeltaTime;
                movementVector = m_NavPath.MoveAlongPath(desiredMovementAmount);

                // If we didn't move stop moving.
                if (movementVector == Vector3.zero)
                {
                    m_MovementState = MovementState.Idle;
                    return;
                }
            }

            m_NavMeshAgent.Move(movementVector);

            // Turn to face the way we're going — unless an attack has planted us facing its aim
            // (see LockFacing). Without that exception a player who walks while firing has their
            // shot leave along the walk direction, because the projectile spawns several physics
            // ticks after the action aimed us.
            if (Time.time < m_FacingLockUntil)
            {
                transform.rotation = Quaternion.LookRotation(m_FacingLockDirection);
            }
            else if (movementVector.sqrMagnitude > 0.000001f)
            {
                transform.rotation = Quaternion.LookRotation(movementVector);
            }

            // After moving adjust the position of the dynamic rigidbody.
            m_Rigidbody.position = transform.position;
            m_Rigidbody.rotation = transform.rotation;
        }

        /// <summary>
        /// Retrieves the speed for this character's class.
        /// </summary>
        // ── Salto y movimiento fuera de la navegacion ────────────────────────────────────────

        /// <summary>
        /// Server: arranca un salto de verdad. Devuelve false si no puede (ya esta en el aire, o
        /// en medio de una carga o un empujon).
        /// </summary>
        public bool Jump()
        {
            if (IsAirborne || IsPerformingForcedMovement()) return false;

            if (!m_OffMesh)
            {
                // Seguir lo que venia haciendo: el salto no corta la caminata ni el camino.
                if (m_MovementState == MovementState.PathFollowing) m_NavPath.Clear();
                if (m_MovementState == MovementState.PathFollowing) m_MovementState = MovementState.Idle;
                m_NavMeshAgent.enabled = false;
                m_OffMesh = true;
            }

            m_Grounded = false;
            m_VerticalSpeed = MovementRules.JumpVelocity;
            m_OffMeshSince = Time.time;
            return true;
        }

        /// <summary>Vuelve a la navegacion, en el punto navegable mas cercano.</summary>
        void ReturnToMesh()
        {
            if (!m_OffMesh) return;
            m_OffMesh = false;
            m_Grounded = true;
            m_VerticalSpeed = 0f;
            m_NavMeshAgent.enabled = true;
            if (NavMesh.SamplePosition(transform.position, out var hit, 3f, NavMesh.AllAreas))
            {
                m_NavMeshAgent.Warp(hit.position);
            }

            m_Rigidbody.position = transform.position;
        }

        /// <summary>
        /// Un paso fuera de la navegacion: lo horizontal con choques (como en el piso, mismas
        /// velocidades), y lo vertical con gravedad hasta apoyar en algo.
        /// </summary>
        void PerformOffMesh()
        {
            var horizontal = OffMeshHorizontal();
            var position = transform.position;
            if (horizontal.sqrMagnitude > 0.0000001f) position = SlideMove(position, horizontal);

            if (m_Grounded)
            {
                // Arriba de algo: sigue apoyado (con escalones chicos) o se cae por el borde.
                if (ProbeSupport(position, MovementRules.StepHeight, out float supportY, out var support))
                {
                    position.y = supportY;
                    if (IsFloor(support, position)) { Place(position, horizontal); ReturnToMesh(); return; }
                }
                else
                {
                    m_Grounded = false;
                    m_VerticalSpeed = 0f;
                    m_OffMeshSince = Time.time;
                }
            }

            if (!m_Grounded)
            {
                float dy = MovementRules.FallStep(ref m_VerticalSpeed, Time.fixedDeltaTime);
                if (dy > 0f && HitsCeiling(position, dy)) { m_VerticalSpeed = 0f; dy = 0f; }

                // Solo se aterriza bajando: subiendo se atraviesa el borde de lo que se pasa.
                if (m_VerticalSpeed <= 0f
                    && ProbeSupport(position, -dy + k_Skin, out float landY, out var landedOn)
                    && position.y + dy <= landY + k_Skin)
                {
                    position.y = landY;
                    m_Grounded = true;
                    m_VerticalSpeed = 0f;
                    if (IsFloor(landedOn, position)) { Place(position, horizontal); ReturnToMesh(); return; }
                }
                else
                {
                    position.y += dy;
                }

                // Se cayo por donde no hay nada (no deberia pasar con las paredes de la arena).
                if (Time.time - m_OffMeshSince > k_MaxAirSeconds) { Place(position, horizontal); ReturnToMesh(); return; }
            }

            Place(position, horizontal);
        }

        /// <summary>Lo que se mueve en horizontal este paso, segun el estado: igual que en el piso.</summary>
        Vector3 OffMeshHorizontal()
        {
            float dt = Time.fixedDeltaTime;
            switch (m_MovementState)
            {
                case MovementState.DirectMoving:
                    return m_DirectMoveDirection * (GetBaseMovementSpeed() * dt);
                case MovementState.Charging:
                case MovementState.Knockback:
                    m_SpecialModeDurationRemaining -= dt;
                    if (m_SpecialModeDurationRemaining <= 0f)
                    {
                        m_MovementState = MovementState.Idle;
                        return Vector3.zero;
                    }

                    var along = m_MovementState == MovementState.Charging ? transform.forward : m_KnockbackVector;
                    along.y = 0f;
                    return along.normalized * (m_ForcedSpeed * dt);
                case MovementState.PathFollowing:
                    // Seguir un camino necesita la navegacion: arriba de una caja no hay. Se
                    // corta; lo que lo pidio (una persecucion) lo vuelve a pedir al bajar.
                    m_NavPath.Clear();
                    m_MovementState = MovementState.Idle;
                    return Vector3.zero;
                default:
                    return Vector3.zero;
            }
        }

        void Place(Vector3 position, Vector3 horizontal)
        {
            transform.position = position;
            if (Time.time < m_FacingLockUntil)
            {
                transform.rotation = Quaternion.LookRotation(m_FacingLockDirection);
            }
            else if (horizontal.sqrMagnitude > 0.000001f)
            {
                transform.rotation = Quaternion.LookRotation(horizontal);
            }

            m_Rigidbody.position = transform.position;
            m_Rigidbody.rotation = transform.rotation;
        }

        float Radius => m_NavMeshAgent != null ? Mathf.Max(0.2f, m_NavMeshAgent.radius * 0.8f) : 0.4f;
        float Height => m_NavMeshAgent != null ? Mathf.Max(1.2f, m_NavMeshAgent.height) : 1.8f;

        /// <summary>
        /// Mueve en horizontal frenando contra las paredes y resbalando por ellas. La capsula
        /// arranca un escalon arriba de los pies, asi un borde bajo no frena: se sube.
        /// </summary>
        Vector3 SlideMove(Vector3 position, Vector3 move)
        {
            for (int pass = 0; pass < 2 && move.sqrMagnitude > 0.0000001f; pass++)
            {
                float distance = move.magnitude;
                var direction = move / distance;
                float r = Radius;
                var bottom = position + Vector3.up * (MovementRules.StepHeight + r);
                var top = position + Vector3.up * Mathf.Max(MovementRules.StepHeight + r, Height - r);
                if (!Physics.CapsuleCast(bottom, top, r, direction, out var hit, distance + k_Skin, m_SolidMask,
                        QueryTriggerInteraction.Ignore))
                {
                    return position + move;
                }

                float allowed = Mathf.Max(0f, hit.distance - k_Skin);
                position += direction * allowed;
                var normal = hit.normal;
                normal.y = 0f;
                if (normal.sqrMagnitude < 0.0001f) return position;
                normal.Normalize();
                // Lo que falta, sin la parte que empuja contra la pared.
                var rest = direction * (distance - allowed);
                move = rest - normal * Vector3.Dot(rest, normal);
            }

            return position;
        }

        /// <summary>
        /// Lo que hay bajo los pies, buscando desde un escalon arriba hasta
        /// <paramref name="below"/> metros abajo.
        /// </summary>
        bool ProbeSupport(Vector3 position, float below, out float supportY, out Collider support)
        {
            float r = Radius * 0.75f;
            float start = MovementRules.StepHeight + r;
            var origin = position + Vector3.up * start;
            int count = Physics.SphereCastNonAlloc(origin, r, Vector3.down, m_CastHits, start - r + Mathf.Max(0f, below),
                m_SolidMask, QueryTriggerInteraction.Ignore);

            supportY = float.MinValue;
            support = null;
            for (int i = 0; i < count; i++)
            {
                var hit = m_CastHits[i];
                // distance 0 es una forma que ya estaba encimada al arrancar: una pared, no un piso.
                if (hit.distance <= 0f || hit.normal.y < 0.6f) continue;
                if (hit.point.y > supportY)
                {
                    supportY = hit.point.y;
                    support = hit.collider;
                }
            }

            return support != null;
        }

        bool HitsCeiling(Vector3 position, float rise)
        {
            float r = Radius;
            return Physics.SphereCast(position + Vector3.up * (Height - r), r * 0.9f, Vector3.up, out _, rise + k_Skin,
                m_SolidMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// Si lo que se pisa es el piso (y se vuelve a la navegacion) o un objeto (y se sigue a
        /// mano). Piso es la capa Ground o algo grande, y siempre con navegacion debajo; una caja,
        /// un barril o un contenedor no lo son, aunque tengan un pedacito navegable arriba: ahi la
        /// navegacion encerraria al personaje y no lo dejaria bajarse caminando.
        /// </summary>
        bool IsFloor(Collider support, Vector3 position)
        {
            if (support == null) return false;
            bool ground = support.gameObject.layer == LayerMask.NameToLayer("Ground");
            var size = support.bounds.size;
            bool big = size.x >= MovementRules.PropMaxFootprint && size.z >= MovementRules.PropMaxFootprint;
            if (!ground && !big) return false;
            return NavMesh.SamplePosition(position, out var hit, 0.6f, NavMesh.AllAreas)
                   && Mathf.Abs(hit.position.y - position.y) < 0.4f;
        }

        private float GetBaseMovementSpeed()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (SpeedCheatActivated)
            {
                return k_CheatSpeed;
            }
#endif
            CharacterClass characterClass = GameDataSource.Instance.CharacterDataByType[m_CharLogic.CharacterType];
            Assert.IsNotNull(characterClass, $"No CharacterClass data for character type {m_CharLogic.CharacterType}");

            // Monsters are buffed on HP and damage, so they get a single fixed (slow) speed to
            // keep them kiteable: heroes run at 4-7 m/s and must always be able to disengage.
            if (characterClass.IsNpc)
            {
                return NpcBalance.MoveSpeed;
            }

            float speed = characterClass.Speed * GetClassSpeedMultiplier(m_CharLogic.CharacterType);

            // The blue zone. Applied at the very end so it multiplies the class tuning rather than
            // replacing it — a buffed Archer is still slower than a buffed Rogue.
            if (ZoneBoons.HasSpeed((uint)m_CharLogic.netId))
            {
                speed *= ZoneRules.SpeedMultiplier;
            }

            // Las zapatillas del bolso de extraccion.
            speed *= LoadoutRules.SpeedMultiplier(m_CharLogic.Loadout);

            // La ropa (bermuda, botines). Neutra fuera de la extraccion.
            speed *= m_CharLogic.WardrobeBonus.Speed;

            // Corriendo (Shift): mientras dure el aguante, que lleva ServerCharacter.
            if (m_CharLogic.IsSprinting) speed *= MovementRules.SprintMultiplier;

            return speed;
        }

        /// <summary>
        /// Per-class movement tuning applied on top of the CharacterClass asset's Speed.
        /// Lives in code rather than in the .asset because a value edited on disk can be
        /// silently replaced by Unity's cached copy when the build is made.
        /// </summary>
        private static float GetClassSpeedMultiplier(CharacterTypeEnum characterType)
        {
            switch (characterType)
            {
                // The Archer out-ranges everyone; being just as fast as the melee classes on
                // top of that left them with no way to close the distance.
                case CharacterTypeEnum.Archer:
                    return k_ArcherSpeedMultiplier;
                case CharacterTypeEnum.Rogue:
                    return k_RogueSpeedMultiplier;
                default:
                    return 1f;
            }
        }

        private const float k_ArcherSpeedMultiplier = 0.75f;

        /// <summary>
        /// -15% on the Rogue, whose asset ships the highest Speed in the game (7) and which had
        /// never been given a multiplier here.
        /// </summary>
        /// <remarks>
        /// <para>Untouched, the effective speeds were Rogue 7.0, Mage 6.0, Archer 4.5, Tank 4.0 —
        /// the Rogue ran 75% faster than the Tank and 56% faster than the Archer, on top of owning
        /// both a dash and stealth. Nothing could disengage from it and nothing could catch it, so
        /// it chose every fight in the match.</para>
        ///
        /// <para>At 0.85 the Rogue lands on 5.95, level with the Mage. That is deliberate: the
        /// class keeps its mobility, but the mobility now lives in the <i>dash</i> — a resource on
        /// a cooldown that an opponent can watch for and play around — instead of in a permanent
        /// movement-speed lead there was no counter to.</para>
        /// </remarks>
        private const float k_RogueSpeedMultiplier = 0.85f;

        /// <summary>
        /// Determines the appropriate MovementStatus for the character. The
        /// MovementStatus is used by the client code when animating the character.
        /// </summary>
        private MovementStatus GetMovementStatus(MovementState movementState)
        {
            switch (movementState)
            {
                case MovementState.Idle:
                    return MovementStatus.Idle;
                case MovementState.Knockback:
                    return MovementStatus.Uncontrolled;
                default:
                    return MovementStatus.Normal;
            }
        }
    }
}
