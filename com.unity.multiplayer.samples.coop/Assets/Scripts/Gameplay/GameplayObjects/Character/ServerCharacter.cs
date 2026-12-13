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
    public partial class ServerCharacter : NetworkBehaviour, ITargetable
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

        // ── Correr y saltar ───────────────────────────────────────────────────────────────────
        // Sin hooks (el servidor dedicado no los corre) y sin #if: los clientes leen los valores.

        /// <summary>El aguante para correr, de 0 a 255. Se escribe solo cuando cambia algo que se vea.</summary>
        [SyncVar] byte m_StaminaSync = 255;

        /// <summary>Cuenta los saltos. El arco ya no lo dibuja el cliente (el cuerpo sube de verdad); queda para sonido y efectos.</summary>
        [SyncVar] byte m_JumpCount;

        /// <summary>El aguante, de 0 a 1, en los dos lados.</summary>
        public float StaminaFraction => m_StaminaSync / 255f;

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
