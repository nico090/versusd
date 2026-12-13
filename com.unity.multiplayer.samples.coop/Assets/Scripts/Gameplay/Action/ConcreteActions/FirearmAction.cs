using System.Collections.Generic;
using UnityEngine;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.VisualEffects;

namespace VersusD.Gameplay.Actions
{
    /// <summary>
    /// Un disparo de arma de fuego de la extraccion: revolver (una bala), escopeta (abanico de
    /// perdigones) o bengalero (una bengala lenta que deja fuego en el piso).
    /// </summary>
    /// <remarks>
    /// <para><b>Sin .asset.</b> Los tres prototipos los arma <see cref="GameDataSource"/> en codigo,
    /// con <see cref="BuildConfig"/>, en el mismo orden en cliente y servidor: asi tienen el mismo
    /// ActionID en los dos lados y ningun numero depende de un asset que Unity pueda dejar viejo en
    /// el build (ver docs/AGREGAR-PODER.md, "Por que no se escribe el .asset a mano").</para>
    ///
    /// <para><b>El servidor decide todo al disparar.</b> En <see cref="OnStart"/> gasta la bala (si
    /// no hay, o el modo no es extraccion, el tiro no sale), resuelve que pego y manda el resultado
    /// en el pedido: <c>Position</c> es donde termina la bala o donde cae la bengala. El cliente
    /// solo dibuja, sin prefabs (<see cref="ClientFirearmFx"/>).</para>
    ///
    /// <para>No pasa por la cola de acciones (ver <c>ServerActionPlayer.PlayFirearmAction</c>): es
    /// un boton aparte y no espera ni corta el ataque del puesto.</para>
    /// </remarks>
    public class FirearmAction : Action
    {
        /// <summary>Altura de la boca del arma sobre los pies.</summary>
        const float k_MuzzleHeight = 1.1f;

        /// <summary>A que altura sale el tiro (el cliente apunta desde aca).</summary>
        public const float MuzzleHeight = k_MuzzleHeight;


        /// <summary>Radio del tiro: un poco de perdon, para no exigir punteria de pixel.</summary>
        const float k_ShotRadius = 0.3f;

        /// <summary>Radio del golpe directo de la bengala al caer.</summary>
        const float k_FlareHitRadius = 1f;

        /// <summary>Que arma es este prototipo. Publico para que Instantiate lo copie al pool.</summary>
        public Weapon Weapon;

        // Bengalero, solo servidor.
        float m_LandAt;
        bool m_Landed;
        float m_NextBurn;
        readonly List<ServerCharacter> m_Hit = new List<ServerCharacter>();
        static readonly Collider[] s_Overlap = new Collider[32];

        public static ActionConfig BuildConfig(Weapon weapon)
        {
            return new ActionConfig
            {
                Logic = ActionLogic.Firearm,
                Amount = WeaponRules.Damage(weapon),
                Range = WeaponRules.Range(weapon),
                ReuseTimeSeconds = WeaponRules.ReuseSeconds(weapon),
                // Sin tiempo de ejecucion ni duracion: el tiro sale ya, y la bengala termina sola
                // cuando se apaga el fuego (OnUpdate devuelve Stop).
                ExecTimeSeconds = 0f,
                DurationSeconds = 0f,
                BlockingMode = BlockingModeType.OnlyDuringExecTime,
                ActionInterruptible = false,
                IsInterruptableBy = new List<Action>(),
                Projectiles = new ProjectileInfo[0],
                Spawns = new GameObject[0],
                IsFriendly = false,
                // Sin animacion: dispararle al Attack1 del puesto cortaria su golpe.
                Anim = null,
                AnimAnticipation = null,
                DisplayedName = WeaponRules.DisplayName(weapon),
                Description = "Solo para la extracción.",
            };
        }

        public override void Reset()
        {
            base.Reset();
            m_Landed = false;
            m_LandAt = 0f;
            m_NextBurn = 0f;
            m_Hit.Clear();
        }

        // ── Servidor ──────────────────────────────────────────────────────────────────────────

        public override bool OnStart(ServerCharacter shooter)
        {
            if (!shooter.TryConsumeAmmo(Weapon)) return ActionConclusion.Stop;

            // Para donde mira, plano; y el tiro con su inclinacion (arriba o abajo), acotada.
            Vector3 dir = shooter.ResolveAimDirection(Data.Direction);
            Vector3 origin = shooter.physicsWrapper.Transform.position + Vector3.up * k_MuzzleHeight;
            shooter.Movement.LockFacing(dir, 0.3f);
            dir = shooter.IsNpc ? WeaponRules.WithPitch(dir, Data.Direction) : shooter.ResolveShotDirection(Data.Direction);

            float range = WeaponRules.Range(Weapon);
            int damage = shooter.IsNpc ? NpcBalance.ShooterDamage : WeaponRules.Damage(Weapon);

            switch (Weapon)
            {
                case Weapon.Revolver:
                    Data.Position = Shoot(shooter, origin, dir, range, damage, true);
                    break;
                case Weapon.Escopeta:
                    for (int i = 0; i < WeaponRules.Pellets; i++)
                    {
                        var pellet = Quaternion.Euler(0f, WeaponRules.PelletAngle(i), 0f) * dir;
                        Shoot(shooter, origin, pellet, range, damage, true);
                    }

                    Data.Position = origin + dir * range;
                    break;
                case Weapon.Bengalero:
                    // Cae donde apunta, o antes si choca con alguien o con una pared. El lugar se
                    // fija ahora: el que esta ahi tiene el vuelo entero para correrse.
                    Data.Position = Shoot(shooter, origin, dir, range, 0, false);
                    m_LandAt = WeaponRules.FlareTravelSeconds(Vector3.Distance(origin, Data.Position));
                    break;
            }

            Data.Direction = dir;
            Data.TargetIds = null;
            shooter.clientCharacter.RpcPlayAction(Data);
            return ActionConclusion.Continue;
        }

        public override bool OnUpdate(ServerCharacter shooter)
        {
            if (Weapon != Weapon.Bengalero) return ActionConclusion.Stop;

            if (!m_Landed)
            {
                if (TimeRunning < m_LandAt) return ActionConclusion.Continue;
                m_Landed = true;
                m_NextBurn = TimeRunning + WeaponRules.FireTickSeconds;
                Burn(shooter, k_FlareHitRadius, WeaponRules.Damage(Weapon));
                return ActionConclusion.Continue;
            }

            if (TimeRunning >= m_LandAt + WeaponRules.FireSeconds) return ActionConclusion.Stop;
            if (TimeRunning >= m_NextBurn)
            {
                m_NextBurn += WeaponRules.FireTickSeconds;
                Burn(shooter, WeaponRules.FireRadius, WeaponRules.FireDamagePerTick);
            }

            return ActionConclusion.Continue;
        }

        /// <summary>
        /// Una bala: lo primero que toca entre personajes y paredes. Si <paramref name="hurt"/>, le
        /// pega al personaje. Devuelve donde termino.
        /// </summary>
        static Vector3 Shoot(ServerCharacter shooter, Vector3 origin, Vector3 dir, float range, int damage, bool hurt)
        {
            // La bala tambien saca la pelota que se cruza en el camino.
            var end = ShootRay(shooter, origin, dir, range, damage, hurt);
            VersusD.Gameplay.GameState.ServerImpacts.Shot(origin, end, k_ShotRadius, shooter);
            return end;
        }

        static Vector3 ShootRay(ServerCharacter shooter, Vector3 origin, Vector3 dir, float range, int damage, bool hurt)
        {
            // El piso tambien frena: ahora se puede tirar para abajo.
            int mask = LayerMask.GetMask("PCs", "NPCs", "Environment", "Ground");
            int environment = LayerMask.NameToLayer("Environment");
            int ground = LayerMask.NameToLayer("Ground");
            var hits = Physics.SphereCastAll(origin, k_ShotRadius, dir, range, mask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (var hit in hits)
            {
                int layer = hit.collider.gameObject.layer;
                if (layer == environment || layer == ground)
                {
                    // Una pared que ya tocaba al salir (distancia 0) no frena: es la que esta al lado.
                    if (hit.distance <= 0f) continue;
                    return origin + dir * hit.distance;
                }

                var victim = hit.collider.GetComponentInParent<ServerCharacter>();
                if (victim == null || victim == shooter || victim.LifeState != LifeState.Alive) continue;
                // Entre policias no se tiran: la bala los atraviesa.
                if (shooter.IsNpc && victim.IsNpc) continue;

                if (hurt && damage > 0) victim.ApplyHealthChange(shooter, -damage);
                return origin + dir * Mathf.Max(hit.distance, 0.5f);
            }

            return origin + dir * range;
        }

        /// <summary>Daño en un circulo alrededor de donde cayo la bengala. El que disparo no se quema.</summary>
        void Burn(ServerCharacter shooter, float radius, int damage)
        {
            int count = Physics.OverlapSphereNonAlloc(Data.Position, radius + 1f, s_Overlap,
                LayerMask.GetMask("PCs", "NPCs"), QueryTriggerInteraction.Ignore);
            m_Hit.Clear();
            for (int i = 0; i < count; i++)
            {
                var victim = s_Overlap[i].GetComponentInParent<ServerCharacter>();
                if (victim == null || victim == shooter || victim.LifeState != LifeState.Alive || m_Hit.Contains(victim)) continue;

                // En el plano: la bengala cae a la altura del pecho y el fuego quema en el piso.
                var at = victim.physicsWrapper.Transform.position;
                var flat = new Vector2(at.x - Data.Position.x, at.z - Data.Position.z);
                if (flat.magnitude > radius) continue;

                m_Hit.Add(victim);
                victim.ApplyHealthChange(shooter, -damage);
            }
        }

        // ── Cliente ───────────────────────────────────────────────────────────────────────────

        public override bool OnStartClient(ClientCharacter clientCharacter)
        {
            base.OnStartClient(clientCharacter);

            // El tiro se dibuja desde la boca del arma que se ve en la mano (la derecha); el daño
            // lo sigue calculando el servidor desde el pecho.
            if (!VersusD.Gameplay.VisualEffects.ClientWeaponModels.TryGetMuzzle(clientCharacter.transform, out var origin))
            {
                origin = clientCharacter.transform.position + Vector3.up * k_MuzzleHeight;
            }

            Vector3 dir = Data.Direction.sqrMagnitude > 0.0001f ? Data.Direction.normalized : clientCharacter.transform.forward;
            float range = WeaponRules.Range(Weapon);
            Vector3 end = Data.Position != Vector3.zero ? Data.Position : origin + dir * range;

            switch (Weapon)
            {
                case Weapon.Revolver:
                    ClientFirearmFx.Shot(origin, end);
                    break;
                case Weapon.Escopeta:
                    ClientFirearmFx.Flash(origin);
                    for (int i = 0; i < WeaponRules.Pellets; i++)
                    {
                        var pellet = Quaternion.Euler(0f, WeaponRules.PelletAngle(i), 0f) * dir;
                        ClientFirearmFx.Tracer(origin, origin + pellet * range, 0.035f);
                    }

                    break;
                case Weapon.Bengalero:
                    ClientFirearmFx.Flare(origin, end);
                    break;
            }

            return ActionConclusion.Stop;
        }

        public override bool OnUpdateClient(ClientCharacter clientCharacter) => ActionConclusion.Stop;
    }
}
