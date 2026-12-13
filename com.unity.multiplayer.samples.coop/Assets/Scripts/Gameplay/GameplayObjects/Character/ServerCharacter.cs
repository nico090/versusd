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
    /// <summary>
    /// Contains all NetworkVariables, RPCs and server-side logic of a character.
    /// This class was separated in two to keep client and server context self contained. This way you don't have to continuously ask yourself if code is running client or server side.
    /// </summary>
    [RequireComponent(typeof(NetworkHealthState),
        typeof(NetworkLifeState),
        typeof(NetworkAvatarGuidState))]
    public class ServerCharacter : NetworkBehaviour, ITargetable
    {
        [FormerlySerializedAs("m_ClientVisualization")]
        [SerializeField]
        ClientCharacter m_ClientCharacter;

        public ClientCharacter clientCharacter => m_ClientCharacter;

        // Mirror uses netId (uint); expose as ulong to match IDamageable and legacy TargetId patterns
        public ulong NetworkObjectId => (ulong)(uint)netId;

        [SerializeField]
        CharacterClass m_CharacterClass;

        public CharacterClass CharacterClass
        {
            get
            {
                if (m_CharacterClass == null)
                {
                    m_CharacterClass = m_State.RegisteredAvatar.CharacterClass;
                }

                return m_CharacterClass;
            }

            set => m_CharacterClass = value;
        }

        /// Indicates how the character's movement should be depicted.
        [SyncVar(hook = nameof(OnMovementStatusChanged))]
        MovementStatus m_MovementStatus;
        public MovementStatus MovementStatus
        {
            get => m_MovementStatus;
            set => m_MovementStatus = value;
        }

        public event Action<MovementStatus, MovementStatus> MovementStatusChanged;

        void OnMovementStatusChanged(MovementStatus oldValue, MovementStatus newValue)
        {
            MovementStatusChanged?.Invoke(oldValue, newValue);
        }

        [SyncVar(hook = nameof(OnHeldNetworkObjectChanged))]
        ulong m_HeldNetworkObject;
        public ulong HeldNetworkObject
        {
            get => m_HeldNetworkObject;
            set => m_HeldNetworkObject = value;
        }

        public event Action<ulong, ulong> HeldNetworkObjectChanged;

        void OnHeldNetworkObjectChanged(ulong oldValue, ulong newValue)
        {
            HeldNetworkObjectChanged?.Invoke(oldValue, newValue);
        }

        /// <summary>
        /// Indicates whether this character is in "stealth mode" (invisible to monsters and other players).
        /// </summary>
        [SyncVar(hook = nameof(OnIsStealthyChanged))]
        bool m_IsStealthy;
        public bool IsStealthy
        {
            get => m_IsStealthy;
            set => m_IsStealthy = value;
        }

        public event Action<bool, bool> IsStealthyChanged;

        void OnIsStealthyChanged(bool oldValue, bool newValue)
        {
            IsStealthyChanged?.Invoke(oldValue, newValue);
        }

        /// <summary>
        /// Extraccion: este personaje salio de la cancha por una salida. Queda en el mundo pero
        /// fuera del juego: invisible, sin colision, sin input, y nadie lo puede elegir de objetivo.
        /// </summary>
        /// <remarks>
        /// No se reusa el sigilo (<see cref="IsStealthy"/>): el sigilo muestra al dueño un modelo
        /// translucido y se corta al atacar, y aca no tiene que volver nunca.
        ///
        /// Trampa del DS: el hook no corre en un servidor dedicado headless, asi que lo que el
        /// servidor necesita (sacar colisiones, cortar acciones) se hace en
        /// <see cref="ServerSetExtracted"/> y no en el hook.
        /// </remarks>
        [SyncVar(hook = nameof(OnExtractedSync))]
        bool m_Extracted;

        public bool IsExtracted => m_Extracted;

        /// <summary>Se dispara en clientes (y en el host) cuando cambia <see cref="IsExtracted"/>.</summary>
        public event Action<bool> ExtractedChanged;

        void OnExtractedSync(bool oldValue, bool newValue)
        {
            SetCollidersEnabled(!newValue);
            ExtractedChanged?.Invoke(newValue);
        }

        /// <summary>Server-only: saca (o devuelve) a este personaje del juego.</summary>
        public void ServerSetExtracted(bool extracted)
        {
            if (!isServer || m_Extracted == extracted) return;

            m_Extracted = extracted;

            if (extracted)
            {
                m_ServerActionPlayer.ClearActions(true);
                m_Movement.CancelMove();
                ServerSetMovementDirection(Vector3.zero);
            }

            SetCollidersEnabled(!extracted);
        }

        void SetCollidersEnabled(bool enabled)
        {
            foreach (var col in GetComponentsInChildren<Collider>(true))
            {
                col.enabled = enabled;
            }
        }

        public NetworkHealthState NetHealthState { get; private set; }

        /// <summary>
        /// The active target of this character.
        /// </summary>
        [SyncVar(hook = nameof(OnTargetIdChanged))]
        ulong m_TargetId;
        public ulong TargetId
        {
            get => m_TargetId;
            set => m_TargetId = value;
        }

        public event Action<ulong, ulong> TargetIdChanged;

        void OnTargetIdChanged(ulong oldValue, ulong newValue)
        {
            TargetIdChanged?.Invoke(oldValue, newValue);
        }

        /// <summary>
        /// Current HP. This value is populated at startup time from CharacterClass data.
        /// </summary>
        public int HitPoints
        {
            get => NetHealthState.HitPoints;
            private set => NetHealthState.HitPoints = value;
        }

        public NetworkLifeState NetLifeState { get; private set; }

        /// <summary>
        /// The server-assigned id of the connection that owns this character (0 for the host / non-owned objects).
        /// </summary>
        public ulong OwnerClientId => (ulong)(uint)(connectionToClient?.connectionId ?? 0);

        /// <summary>
        /// Current LifeState. Only Players should enter the FAINTED state.
        /// </summary>
        public LifeState LifeState
        {
            get => NetLifeState.LifeState;
            private set => NetLifeState.LifeState = value;
        }

        /// <summary>
        /// Returns true if this Character is an NPC.
        /// </summary>
        public bool IsNpc => CharacterClass.IsNpc;

        /// <summary>
        /// Max HP for this character: the PvP-adjusted pool from <see cref="HeroBalance"/> for
        /// heroes, the buffed pool from <see cref="NpcBalance"/> for monsters. Use this everywhere
        /// instead of BaseHP.Value so spawn HP, damage clamping and health bars all agree on the
        /// same ceiling.
        /// </summary>
        public int MaxHitPoints => CharacterClass.IsNpc
            ? NpcBalance.GetMaxHitPoints(CharacterClass, CharacterClass.BaseHP.Value)
            : (int)Math.Round(LoadoutRules.MaxHitPoints(
                HeroBalance.GetMaxHitPoints(CharacterClass.CharacterType, CharacterClass.BaseHP.Value), m_Loadout)
                * WardrobeBonus.MaxHp);

        /// <summary>
        /// Extraccion: el equipo con el que entro a la incursion (botiquin, zapatillas...). Una
        /// SyncVar sin hook y sin <c>#if</c>: la lee <see cref="MaxHitPoints"/> en los dos lados,
        /// asi la barra de vida del cliente y el tope del servidor son el mismo numero.
        /// </summary>
        [SyncVar]
        LoadoutItems m_Loadout;

        public LoadoutItems Loadout => m_Loadout;

        /// <summary>Server-only: pone el equipo y, si estaba con la vida llena, la sube al nuevo tope.</summary>
        [Server]
        public void SetLoadout(LoadoutItems items)
        {
            bool wasFull = HitPoints >= MaxHitPoints;
            m_Loadout = items;
            if (wasFull) HitPoints = MaxHitPoints;
        }

        // ── Ropa ──────────────────────────────────────────────────────────────────────────────

        // Una SyncVar por ranura, sin hook y nunca bajo #if (ver CLAUDE.md): la ropa se ve en
        // todos los modos, asi que viaja siempre. ClientBarraTint la lee cada frame.
        [SyncVar] Garment m_OutfitCabeza;
        [SyncVar] Garment m_OutfitTorso;
        [SyncVar] Garment m_OutfitPiernas;
        [SyncVar] Garment m_OutfitCalzado;

        /// <summary>
        /// Si la ropa da mejoras en esta partida. Lo decide el servidor con
        /// <see cref="WardrobeRules.Counts"/> y viaja para que la barra de vida del cliente use
        /// el mismo tope que el servidor, sin que el cliente tenga que saber el modo.
        /// </summary>
        [SyncVar] bool m_OutfitCounts;

        public Outfit Outfit => new Outfit
        {
            Cabeza = m_OutfitCabeza, Torso = m_OutfitTorso, Piernas = m_OutfitPiernas, Calzado = m_OutfitCalzado,
        };

        /// <summary>Lo que aporta la ropa puesta. Neutro fuera de la extraccion y en los monstruos.</summary>
        public WardrobeBonus WardrobeBonus => IsNpc ? WardrobeBonus.None : WardrobeRules.BonusFor(Outfit, m_OutfitCounts);

        /// <summary>
        /// Server-only: viste al personaje. Las mejoras cuentan solo si el modo de la partida es
        /// extraccion; la prenda se ve igual en cualquiera. Si estaba con la vida llena, la sube
        /// al nuevo tope, como <see cref="SetLoadout"/>.
        /// </summary>
        [Server]
        public void SetOutfit(Outfit outfit, GameMode mode)
        {
            bool wasFull = HitPoints >= MaxHitPoints;
            m_OutfitCabeza = outfit.Cabeza;
            m_OutfitTorso = outfit.Torso;
            m_OutfitPiernas = outfit.Piernas;
            m_OutfitCalzado = outfit.Calzado;
            m_OutfitCounts = WardrobeRules.Counts(mode);
            if (wasFull) HitPoints = MaxHitPoints;
        }

        // ── Arma de fuego ─────────────────────────────────────────────────────────────────────

        // Sin hook y nunca bajo #if. Fuera de la extraccion quedan en None y 0.
        [SyncVar] Weapon m_Weapon;
        [SyncVar] byte m_Ammo;

        /// <summary>
        /// True si el arma esta en la mano (la eligio con Q o la rueda); false si esta guardada en
        /// la espalda. Solo visual: lo dibujan todos los clientes (ClientBarraTint).
        /// </summary>
        [SyncVar] bool m_FirearmDrawn;

        /// <summary>True si tiene el arma en la mano y no guardada.</summary>
        public bool FirearmDrawn => m_FirearmDrawn && m_Weapon != Weapon.None;

        /// <summary>
        /// Server: uno de cada <see cref="NpcBalance.ShooterEvery"/> policias comunes sale con
        /// revolver (el comisario no). Por netId, asi no depende del azar del orden de aparicion.
        /// </summary>
        [Server]
        void ArmPoliceIfShooter()
        {
            if (!IsNpc || CharacterType == CharacterTypeEnum.ImpBoss) return;
            if (netId % NpcBalance.ShooterEvery != 0) return;
            m_Weapon = Weapon.Revolver;
            m_Ammo = 0;
            m_FirearmDrawn = true;
        }

        /// <summary>El jugador saca o guarda el arma (cambiar de mano, tipo Fortnite).</summary>
        [Command]
        public void CmdSetFirearmDrawn(bool drawn)
        {
            ServerSetFirearmDrawn(drawn);
        }

        /// <summary>Server: saca o guarda el arma. Los bots la llevan siempre en la mano.</summary>
        [Server]
        public void ServerSetFirearmDrawn(bool drawn)
        {
            m_FirearmDrawn = drawn && m_Weapon != Weapon.None;
        }

        /// <summary>El arma que lleva encima. <see cref="Weapon.None"/> fuera de la extraccion.</summary>
        public Weapon Weapon => m_Weapon;

        /// <summary>Balas que le quedan.</summary>
        public int Ammo => m_Ammo;

        /// <summary>
        /// Server-only: le da el arma con la municion llena. En un modo que no es extraccion no le da
        /// nada, aunque el master la haya mandado: el que decide es el servidor dedicado.
        /// </summary>
        [Server]
        public void SetWeapon(Weapon weapon, GameMode mode)
        {
            if (IsNpc || !WeaponRules.Allowed(mode) || Array.IndexOf(WeaponRules.All, weapon) < 0) weapon = Weapon.None;
            m_Weapon = weapon;
            m_Ammo = (byte)WeaponRules.Ammo(weapon);
            if (weapon == Weapon.None) m_FirearmDrawn = false;
        }

        // ── Partidas por relay: lo que el jugador trae del master ─────────────────────────────

        // En un servidor dedicado la ropa y el equipo los pide el servidor al master (ServerWardrobe,
        // ServerExtractionDirector). En una partida por relay no hay quien los pida con autoridad: el
        // cliente los trae con su sesion y los reclama aca. El master ya los saco del bolso; lo que
        // se le cree al cliente esta acotado (ropa valida, una sola vez el equipo, solo extraccion).

        bool m_GearClaimed;

        static bool TrustsClientClaims => VersusD.DedicatedServer.DedicatedServerBootstrapper.Current == null;

        /// <summary>Partida por relay: el jugador se pone la ropa que tiene puesta en el master.</summary>
        [Command]
        public void CmdClaimOutfit(Garment cabeza, Garment torso, Garment piernas, Garment calzado)
        {
            if (!TrustsClientClaims || IsNpc) return;
            var outfit = WardrobeRules.Sanitize(new Outfit
            {
                Cabeza = cabeza, Torso = torso, Piernas = piernas, Calzado = calzado,
            });
            SetOutfit(outfit, MatchSettings.Mode);
        }

        /// <summary>
        /// Partida por relay, extraccion: el equipo y el arma con los que entra, que el master ya
        /// saco de su bolso (raid-start propio). Una sola vez por personaje.
        /// </summary>
        [Command]
        public void CmdClaimGear(LoadoutItems items, Weapon weapon)
        {
            if (!TrustsClientClaims || IsNpc || m_GearClaimed) return;
            if (MatchSettings.Mode != GameMode.Extraction) return;
            m_GearClaimed = true;
            SetLoadout(items & (LoadoutItems.Botiquin | LoadoutItems.Zapatillas | LoadoutItems.Manopla | LoadoutItems.Seguro));
            SetWeapon(weapon, MatchSettings.Mode);
        }

        /// <summary>
        /// Server-only: gasta una bala de <paramref name="weapon"/> si es la que lleva, le quedan
        /// balas y el modo es extraccion. False si no se puede disparar: la accion no sale.
        /// </summary>
        [Server]
        public bool TryConsumeAmmo(Weapon weapon)
        {
            if (weapon == Weapon.None || m_Weapon != weapon) return false;
            // Los policias armados no se quedan sin balas, y tiran en cualquier modo.
            if (IsNpc) return true;
            if (m_Ammo == 0) return false;
            if (!WeaponRules.Allowed(MatchSettings.Mode)) return false;
            m_Ammo--;
            return true;
        }

        public bool IsValidTarget => LifeState != LifeState.Dead && !m_Extracted;

        /// <summary>
        /// Returns true if the Character is currently in a state where it can play actions, false otherwise.
        /// </summary>
        public bool CanPerformActions => LifeState == LifeState.Alive;

        /// <summary>
        /// Character Type. This value is populated during character selection.
        /// </summary>
        public CharacterTypeEnum CharacterType => CharacterClass.CharacterType;

        private ServerActionPlayer m_ServerActionPlayer;

        /// <summary>
        /// The Character's ActionPlayer. This is mainly exposed for use by other Actions. In particular, users are discouraged from
        /// calling 'PlayAction' directly on this, as the ServerCharacter has certain game-level checks it performs in its own wrapper.
        /// </summary>
        public ServerActionPlayer ActionPlayer => m_ServerActionPlayer;

        [SerializeField]
        [Tooltip("If set to false, an NPC character will be denied its brain (won't attack or chase players)")]
        private bool m_BrainEnabled = true;

        [SerializeField]
        [Tooltip("Setting negative value disables destroying object after it is killed.")]
        private float m_KilledDestroyDelaySeconds = 3.0f;

        [SerializeField]
        [Tooltip("If set, the ServerCharacter will automatically play the StartingAction when it is created. ")]
        private Action m_StartingAction;


        [SerializeField]
        DamageReceiver m_DamageReceiver;

        [SerializeField]
        ServerCharacterMovement m_Movement;

        public ServerCharacterMovement Movement => m_Movement;

        [SerializeField]
        PhysicsWrapper m_PhysicsWrapper;

        public PhysicsWrapper physicsWrapper => m_PhysicsWrapper;

        [SerializeField]
        ServerAnimationHandler m_ServerAnimationHandler;

        public ServerAnimationHandler serverAnimationHandler => m_ServerAnimationHandler;

        private AIBrain m_AIBrain;
        NetworkAvatarGuidState m_State;

        ServerCharacter m_LastLethalInflicter;

        /// <summary>
        /// The last ServerCharacter whose attack reduced this character's HP to 0.
        /// Null if death had no attributable attacker.
        /// </summary>
        public ServerCharacter LastLethalInflicter => m_LastLethalInflicter;

        // Server-only spawn-protection deadline (Time.time). While Time.time is below this,
        // incoming damage is ignored. Plain field (not a SyncVar): damage resolution is
        // server-authoritative, so clients don't need it. Crucially this is NOT the
        // #if-gated god-mode path — that check is compiled out of the release DS build.
        float m_InvulnerableUntilTime;

        /// <summary>Server-only: grant brief damage immunity (e.g. spawn protection after a respawn).</summary>
        public void SetInvulnerable(float seconds)
        {
            m_InvulnerableUntilTime = Time.time + seconds;
            // Se llama justo despues de ubicarlo en el punto de respawn: ese es su piso.
            m_SpawnY = transform.position.y;
        }

        /// <summary>
        /// Server: la altura a la que aparecio por ultima vez. Caer mas de
        /// <see cref="DeathmatchRules.FallDeathDepth"/> por debajo es caerse del escenario.
        /// </summary>
        float m_SpawnY;

        /// <summary>
        /// Server-only: drop any spawn protection immediately. Called the moment the character uses
        /// an offensive action — the shield is there to stop spawn-camping, not to let you open a
        /// fight for free while untouchable.
        /// </summary>
        public void CancelInvulnerability()
        {
            m_InvulnerableUntilTime = 0f;
        }

        /// <summary>
        /// Server-only: set while the match is over (final table on screen). Player commands are
        /// dropped so nobody can sneak in a kill after the buzzer. Static because it is a property
        /// of the match, not of any one character, and a server process runs exactly one match.
        /// </summary>
        public static bool MatchInputFrozen { get; set; }

        /// <summary>
        /// Server-only: set for the length of <see cref="MatchPhase.Warmup"/>. Players take no
        /// damage while it is on, so the warm-up is somewhere to try the controls out rather than
        /// a head start for whoever loaded in first. Static for the same reason as
        /// <see cref="MatchInputFrozen"/>: it describes the match, and a server process runs one.
        /// </summary>
        /// <remarks>
        /// Deliberately protects players only, not NPCs — the imps standing around the map are the
        /// one thing worth swinging at during a warm-up, and killing one pays nothing while
        /// the score tracker is holding the scoring shut.
        /// </remarks>
        public static bool MatchWarmup { get; set; }

        /// <summary>
        /// Server-only: true si dos personajes juegan para el mismo equipo. Lo pone el estado de
        /// la partida cuando arranca en el servidor (el personaje no conoce la tabla); null fuera
        /// de una partida. Sin equipos (deathmatch, extraccion) siempre da false.
        /// </summary>
        public static System.Func<ServerCharacter, ServerCharacter, bool> AreTeammates { get; set; }

        void Awake()
        {
            m_ServerActionPlayer = new ServerActionPlayer(this);
            NetLifeState = GetComponent<NetworkLifeState>();
            NetHealthState = GetComponent<NetworkHealthState>();
            m_State = GetComponent<NetworkAvatarGuidState>();

            // El jefe es mas chico que en el prefab. Awake corre una vez en cada proceso (servidor y
            // cliente), asi los dos lo ven igual sin sincronizar la escala; collider y agente se
            // achican con el transform.
            if (m_CharacterClass != null && m_CharacterClass.CharacterType == CharacterTypeEnum.ImpBoss)
            {
                transform.localScale *= NpcBalance.BossScale;
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ClientCharacters.Add(this);
        }

        public override void OnStopClient()
        {
            ClientCharacters.Remove(this);
            base.OnStopClient();
        }

        public override void OnStartServer()
        {
            m_SpawnY = transform.position.y;
            ArmPoliceIfShooter();
            NetLifeState.LifeStateChanged += OnLifeStateChanged;
            m_DamageReceiver.DamageReceived += ReceiveHP;
            m_DamageReceiver.CollisionEntered += CollisionEntered;
            m_DamageReceiver.GetTotalDamageFunc += GetTotalDamage;

            if (IsNpc)
            {
                m_AIBrain = new AIBrain(this, m_ServerActionPlayer);
            }

            if (m_StartingAction != null)
            {
                var startingAction = new ActionRequestData() { ActionID = m_StartingAction.ActionID };
                PlayAction(ref startingAction);
            }
            InitializeHitPoints();
        }

        public override void OnStopServer()
        {
            NetLifeState.LifeStateChanged -= OnLifeStateChanged;

            if (m_DamageReceiver)
            {
                m_DamageReceiver.DamageReceived -= ReceiveHP;
                m_DamageReceiver.CollisionEntered -= CollisionEntered;
                m_DamageReceiver.GetTotalDamageFunc -= GetTotalDamage;
            }
        }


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

        // ── Correr y saltar ───────────────────────────────────────────────────────────────────
        // Sin hooks (el servidor dedicado no los corre) y sin #if: los clientes leen los valores.

        /// <summary>El aguante para correr, de 0 a 255. Se escribe solo cuando cambia algo que se vea.</summary>
        [SyncVar] byte m_StaminaSync = 255;

        /// <summary>Cuenta los saltos. El arco ya no lo dibuja el cliente (el cuerpo sube de verdad); queda para sonido y efectos.</summary>
        [SyncVar] byte m_JumpCount;

        /// <summary>El aguante, de 0 a 1, en los dos lados.</summary>
        public float StaminaFraction => m_StaminaSync / 255f;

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

        void InitializeHitPoints()
        {
            HitPoints = MaxHitPoints;

            if (!IsNpc)
            {
                SessionPlayerData? sessionPlayerData = SessionManager<SessionPlayerData>.Instance.GetPlayerData((ulong)(uint)(connectionToClient?.connectionId ?? 0));
                if (sessionPlayerData is { HasCharacterSpawned: true })
                {
                    HitPoints = sessionPlayerData.Value.CurrentHitPoints;
                    if (HitPoints <= 0)
                    {
                        LifeState = LifeState.Fainted;
                    }
                }
            }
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

        void OnLifeStateChanged(LifeState prevLifeState, LifeState lifeState)
        {
            if (lifeState != LifeState.Alive)
            {
                m_ServerActionPlayer.ClearActions(true);
                m_Movement.CancelMove();
            }
        }

        IEnumerator KilledDestroyProcess(float delaySeconds)
        {
            yield return new WaitForSeconds(delaySeconds);

            if (gameObject != null)
            {
                NetworkServer.Destroy(gameObject);
            }
        }

        /// <summary>
        /// Directly apply an HP change to this character, routed through the normal
        /// healing/damage pipeline (respects the alive-check, healing buffs, clamping, etc.).
        /// Used by self-targeted actions such as the Mage's self-heal, which don't go through
        /// the usual foe-detection path. Positive = heal, negative = damage.
        /// </summary>
        public void ApplyHealthChange(ServerCharacter inflicter, int hitPoints)
        {
            m_DamageReceiver.ReceiveHitPoints(inflicter, hitPoints);
        }

        /// <summary>
        /// Receive an HP change from somewhere. Could be healing or damage.
        /// </summary>
        /// <param name="inflicter">Person dishing out this damage/healing. Can be null. </param>
        /// <param name="HP">The HP to receive. Positive value is healing. Negative is damage.  </param>
        void ReceiveHP(ServerCharacter inflicter, int HP)
        {
            // Alguien que ya salio de la cancha no recibe nada: ni daño ni curacion.
            if (m_Extracted)
            {
                return;
            }

            //to our own effects, and modify the damage or healing as appropriate. But in this game, we just take it straight.
            if (HP > 0)
            {
                m_ServerActionPlayer.OnGameplayActivity(Action.GameplayActivity.Healed);
                float healingMod = m_ServerActionPlayer.GetBuffedValue(Action.BuffableValue.PercentHealingReceived);
                HP = (int)(HP * healingMod);
            }
            else
            {
                // Nobody can be hurt during the warm-up. Checked here, at the one point every
                // source of damage funnels through, so it covers players, imps, hazard zones and
                // anything added later without each of them having to know about the phase.
                if (MatchWarmup && !IsNpc)
                {
                    return;
                }

                // Por equipos no hay fuego amigo. Aca, por la misma razon que el calentamiento:
                // cubre cuerpo a cuerpo, area, proyectiles y meteoro sin tocar cada accion.
                if (inflicter != null && inflicter != this && AreTeammates != null && AreTeammates(inflicter, this))
                {
                    return;
                }

                // Spawn protection / brief immunity. Unconditional (unlike the god-mode
                // check below, which the release dedicated-server build compiles out), so
                // post-respawn invulnerability actually works on the headless server.
                if (Time.time < m_InvulnerableUntilTime)
                {
                    return;
                }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                // Don't apply damage if god mode is on
                if (NetLifeState.IsGodMode)
                {
                    return;
                }
#endif

                // Monsters hit harder than their Action .assets say. Scaling here (the single
                // choke point every melee/projectile/AOE/trample hit passes through) buffs every
                // NPC attack at once, instead of having to touch each action asset.
                // int.MinValue is used by the debug "kill" cheat; leave those alone so negating
                // it can't overflow.
                if (inflicter != null && inflicter.IsNpc && HP > int.MinValue / 4)
                {
                    HP = -NpcBalance.ScaleDamage(-HP, inflicter.CharacterType);
                }

                m_ServerActionPlayer.OnGameplayActivity(Action.GameplayActivity.AttackedByEnemy);
                float damageMod = m_ServerActionPlayer.GetBuffedValue(Action.BuffableValue.PercentDamageReceived);
                HP = (int)(HP * damageMod);

                serverAnimationHandler.SetTrigger("HitReact1");
            }

            // The violet zone, applied to the ATTACKER's buff and only to damage. Done here, at
            // the single point every source of damage passes through, rather than in the actions:
            // there are a dozen of those and any new one would silently miss the buff. Healing is
            // left alone — a damage boon that also doubled the Mage's heal would be a different
            // power entirely.
            if (HP < 0 && inflicter != null && ZoneBoons.HasDamage((uint)inflicter.netId))
            {
                HP = Mathf.RoundToInt(HP * ZoneRules.DamageMultiplier);
            }

            // La manopla del bolso de extraccion, por el mismo embudo y por la misma razon.
            if (HP < 0 && inflicter != null && inflicter.Loadout != LoadoutItems.None)
            {
                HP = Mathf.RoundToInt(HP * LoadoutRules.DamageMultiplier(inflicter.Loadout));
            }

            // La campera del que recibe, tambien por el embudo. Neutra fuera de la extraccion.
            if (HP < 0 && HP > int.MinValue / 4 && !IsNpc)
            {
                HP = Mathf.RoundToInt(HP * WardrobeBonus.DamageTaken);
            }

            // Clamp against MaxHitPoints, not the raw BaseHP asset value: both NpcBalance (monster
            // HP pools) and HeroBalance (the PvP hero pass) move the real ceiling away from BaseHP,
            // and healing past it would hand back HP a class is not supposed to have.
            HitPoints = Mathf.Clamp(HitPoints + HP, 0, MaxHitPoints);

            // La marca de impacto en la mira del que pego. Solo a jugadores: a los monstruos no
            // les sirve, y el embudo es el mismo para golpes, proyectiles, zonas y armas.
            if (HP < 0 && inflicter != null && inflicter != this && !inflicter.IsNpc)
            {
                inflicter.TargetHitConfirmed(HitPoints <= 0);
            }

            if (m_AIBrain != null)
            {
                //let the brain know about the modified amount of damage we received.
                m_AIBrain.ReceiveHP(inflicter, HP);
            }

            //we can't currently heal a dead character back to Alive state.
            //that's handled by a separate function.
            if (HitPoints <= 0)
            {
                Die(inflicter);
            }
        }

        /// <summary>
        /// Server: se cayo del escenario y muere ya, sin pasar por el embudo de daño: ni el
        /// calentamiento ni la proteccion de respawn lo salvan, porque no hay forma de volver.
        /// Nadie se lleva los puntos.
        /// </summary>
        void CheckFall()
        {
            if (LifeState != LifeState.Alive || m_Extracted) return;
            if (!DeathmatchRules.FellOff(transform.position.y, m_SpawnY)) return;
            HitPoints = 0;
            Die(null);
        }

        void Die(ServerCharacter inflicter)
        {
            {
                m_LastLethalInflicter = inflicter;

                if (IsNpc)
                {
                    // Through NpcBalance, which overrides the boss's prefab value of -1 — the
                    // sentinel that was stopping its body from ever being despawned.
                    float destroyDelay = NpcBalance.GetKilledDestroyDelay(CharacterType, m_KilledDestroyDelaySeconds);
                    if (destroyDelay >= 0.0f && LifeState != LifeState.Dead)
                    {
                        StartCoroutine(KilledDestroyProcess(destroyDelay));
                    }

                    LifeState = LifeState.Dead;
                }
                else
                {
                    LifeState = LifeState.Fainted;
                }

                m_ServerActionPlayer.ClearActions(false);
            }
        }

        /// <summary>
        /// Determines a gameplay variable for this character. The value is determined
        /// by the character's active Actions.
        /// </summary>
        /// <param name="buffType"></param>
        /// <returns></returns>
        public float GetBuffedValue(Action.BuffableValue buffType)
        {
            return m_ServerActionPlayer.GetBuffedValue(buffType);
        }

        /// <summary>
        /// Receive a Life State change that brings Fainted characters back to Alive state.
        /// </summary>
        /// <param name="inflicter">Person reviving the character.</param>
        /// <param name="HP">The HP to set to a newly revived character.</param>
        public void Revive(ServerCharacter inflicter, int HP)
        {
            if (LifeState == LifeState.Fainted)
            {
                HitPoints = Mathf.Clamp(HP, 0, MaxHitPoints);
                NetLifeState.LifeState = LifeState.Alive;
            }
        }

        void Update()
        {
            if (isServer)
            {
                TickStamina();
                CheckFall();
            }
            m_ServerActionPlayer.OnUpdate();
            if (m_AIBrain != null && LifeState == LifeState.Alive && m_BrainEnabled)
            {
                m_AIBrain.Update();
            }
        }

        void CollisionEntered(Collision collision)
        {
            if (m_ServerActionPlayer != null)
            {
                m_ServerActionPlayer.CollisionEntered(collision);
            }
        }

        int GetTotalDamage()
        {
            return Math.Max(0, MaxHitPoints - HitPoints);
        }

        /// <summary>
        /// This character's AIBrain. Will be null if this is not an NPC.
        /// </summary>
        public AIBrain AIBrain { get { return m_AIBrain; } }

    }
}
