using System.Collections;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.AI;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.DedicatedServer;
using VersusD.MasterServer;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Server-only: dirige una incursion del modo extraccion. Tira el botin, abre y cierra las
    /// salidas, levanta lo que pisan los jugadores, cuenta el tiempo de salida de cada uno, suelta
    /// el bolso del que cae y termina la partida cuando ya no queda nadie adentro.
    /// </summary>
    /// <remarks>
    /// <para>Un MonoBehaviour suelto creado por <see cref="ServerBossRoomState"/>, igual que
    /// <see cref="ServerZoneSpawner"/>: todo lo que se ve viaja por los SyncList de
    /// <see cref="NetworkGameState"/>, asi que no hace falta un prefab ni un NetworkBehaviour nuevo
    /// en la escena.</para>
    ///
    /// <para>Las reglas en si estan en <see cref="ExtractionLogic"/>, que es pura y tiene tests.
    /// Aca queda lo que necesita el mundo: posiciones, personajes y el SyncList.</para>
    /// </remarks>
    public class ServerExtractionDirector : MonoBehaviour
    {
        /// <summary>Estado por jugador que no hace falta mandar a nadie.</summary>
        class Runner
        {
            public float ExtractProgress;
            public int LastHitPoints = -1;
        }

        NetworkGameState m_GameState;
        Transform[] m_SpawnPoints;
        Vector3 m_Centre;
        int m_NextLootId = 1;
        int m_NextExitId = 100000;
        bool m_Finalized;
        bool m_PoliceAnnounced;
        float m_EmptySince = -1f;

        readonly Dictionary<ulong, Runner> m_Runners = new Dictionary<ulong, Runner>();
        readonly Dictionary<uint, (Vector3 position, CharacterTypeEnum type)> m_LiveNpcs =
            new Dictionary<uint, (Vector3, CharacterTypeEnum)>();
        readonly HashSet<uint> m_SeenThisTick = new HashSet<uint>();
        readonly List<uint> m_Gone = new List<uint>();
        readonly List<ScoreEntry> m_EntryScratch = new List<ScoreEntry>();

        /// <summary>Id de esta incursion para el master server: el inicio y el cierre van juntos.</summary>
        readonly string m_RaidId = System.Guid.NewGuid().ToString("N");

        /// <summary>Lo que llevaba encima cada uno cuando cayo: el seguro salva la mitad de eso.</summary>
        readonly Dictionary<ulong, int> m_CarriedAtDown = new Dictionary<ulong, int>();

        public static ServerExtractionDirector Create(Transform[] playerSpawnPoints, NetworkGameState gameState)
        {
            var go = new GameObject(nameof(ServerExtractionDirector));
            var director = go.AddComponent<ServerExtractionDirector>();
            director.m_GameState = gameState;
            director.m_SpawnPoints = playerSpawnPoints ?? new Transform[0];
            director.m_Centre = Centroid(director.m_SpawnPoints);

            gameState.Loot.Clear();
            for (int i = 0; i < ExtractionRules.InitialLootPiles; i++)
            {
                director.SpawnRandomLoot();
            }

            Debug.Log($"[Extraccion] Director arriba. Centro {director.m_Centre}, " +
                      $"{gameState.Loot.Count} pilas en la cancha.");

            director.StartCoroutine(director.CoroExits());
            director.StartCoroutine(director.CoroLootRespawn());
            director.StartCoroutine(director.CoroTick());
            director.StartCoroutine(director.CoroStartRaid());
            return director;
        }

        void OnDestroy()
        {
            if (m_GameState != null)
            {
                m_GameState.Loot.Clear();
                RemoveAllExits();
            }
        }

        // ── Llamadas desde ServerBossRoomState ────────────────────────────────────────────────

        /// <summary>
        /// Un jugador cayo. Suelta un bolso con todo lo que llevaba y queda fuera de la incursion.
        /// </summary>
        public void OnPlayerDown(ulong clientId)
        {
            int index = m_GameState.IndexOf(clientId);
            if (index < 0) return;

            var entry = m_GameState.Scores[index];
            int dropped = ExtractionLogic.ResolveDown(ref entry);
            m_GameState.Scores[index] = entry;
            m_CarriedAtDown[clientId] = dropped;
            m_Runners.Remove(clientId);

            var character = PlayerServerCharacter.GetPlayerServerCharacter(clientId);
            if (dropped > 0 && character != null && character.physicsWrapper != null)
            {
                AddLoot(LootKind.Bolso, character.physicsWrapper.Transform.position, dropped);
                m_GameState.BroadcastRaidEvent(
                    $"{entry.PlayerName} cayó y soltó {ExtractionRules.FormatMoney(dropped)}");
            }
        }

        /// <summary>
        /// Cierre: el que seguia adentro pierde lo que llevaba. Se llama antes de armar la tabla
        /// final, y es idempotente.
        /// </summary>
        public void FinalizeRaid()
        {
            if (m_Finalized) return;
            m_Finalized = true;

            for (int i = 0; i < m_GameState.Scores.Count; i++)
            {
                var before = m_GameState.Scores[i];
                // Al que agarra la cana le pasa lo mismo que al que cae: el seguro cuenta igual.
                if (before.Status == RaidStatus.InRaid) m_CarriedAtDown[before.ClientId] = before.Carried;
                var after = ExtractionLogic.ResolveAtTimeout(before);
                if (!after.Equals(before))
                {
                    m_GameState.Scores[i] = after;
                }
            }

            RemoveAllExits();
            _ = ReportRaidAsync();
        }

        // ── Progresion (solo servidor dedicado) ───────────────────────────────────────────────

        /// <summary>
        /// Le avisa al master que arranco la incursion: el equipo elegido de cada jugador logueado
        /// sale de su bolso y entra en juego, y se le pone al personaje. Solo en un servidor
        /// dedicado: una partida P2P no se puede auditar, asi que no mueve el bolso de nadie.
        /// </summary>
        IEnumerator CoroStartRaid()
        {
            // Un momento, para que la tabla tenga a todos los que entraron con la partida.
            yield return new WaitForSeconds(1f);
            _ = StartRaidAsync();
        }

        async System.Threading.Tasks.Task StartRaidAsync()
        {
            var facade = DedicatedServerBootstrapper.Current?.Facade;
            if (facade == null || m_GameState == null) return;

            var ids = new List<string>();
            foreach (var entry in m_GameState.Scores)
            {
                if (!entry.IsBot && !string.IsNullOrEmpty(entry.PlayerId)) ids.Add(entry.PlayerId);
            }

            if (ids.Count == 0) return;

            var response = await facade.RaidStartAsync(m_RaidId, ids.ToArray());
            if (response?.loadouts == null || m_GameState == null) return;

            foreach (var loadout in response.loadouts)
            {
                var items = LoadoutRules.FromIds(loadout.items);
                var weapon = WeaponRules.FromId(loadout.weapon);
                if (items == LoadoutItems.None && weapon == Weapon.None) continue;
                foreach (var entry in m_GameState.Scores)
                {
                    if (entry.PlayerId != loadout.player_id) continue;
                    var character = PlayerServerCharacter.GetPlayerServerCharacter(entry.ClientId);
                    if (character != null)
                    {
                        character.SetLoadout(items);
                        // El arma ya salio del bolso en el master: si cae, se pierde; si sale, vuelve.
                        character.SetWeapon(weapon, GameMode.Extraction);
                    }

                    Debug.Log($"[Extraccion] {entry.PlayerName} entra con {items} y {weapon}.");
                }
            }
        }

        /// <summary>Cierre para el master: quien salio, con cuanto, cuantas bajas y quien gano.</summary>
        async System.Threading.Tasks.Task ReportRaidAsync()
        {
            var facade = DedicatedServerBootstrapper.Current?.Facade;
            if (facade == null || m_GameState == null) return;

            int best = 0;
            foreach (var entry in m_GameState.Scores)
            {
                if (!entry.IsBot && entry.Status == RaidStatus.Extracted) best = Mathf.Max(best, entry.Score);
            }

            var results = new List<RaidPlayerResult>();
            bool crowned = false;
            foreach (var entry in m_GameState.Scores)
            {
                if (entry.IsBot || string.IsNullOrEmpty(entry.PlayerId)) continue;
                bool extracted = entry.Status == RaidStatus.Extracted;
                // El que mas saco es el Rey del Puerto. Uno solo, aunque empaten.
                bool won = extracted && best > 0 && entry.Score == best && !crowned;
                crowned |= won;
                results.Add(new RaidPlayerResult
                {
                    player_id = entry.PlayerId,
                    extracted = extracted,
                    cash = extracted ? entry.Score : m_CarriedAtDown.TryGetValue(entry.ClientId, out int c) ? c : 0,
                    kills = entry.PlayerKills,
                    won = won,
                });
            }

            if (results.Count > 0) await facade.RaidResultAsync(m_RaidId, results.ToArray());
        }

        // ── Salidas ───────────────────────────────────────────────────────────────────────────

        IEnumerator CoroExits()
        {
            while (m_GameState != null && m_GameState.Phase == MatchPhase.Warmup)
            {
                yield return null;
            }

            // La primera salida se abre enseguida, para que nadie arranque sin saber que existen.
            yield return new WaitForSeconds(4f);

            while (m_GameState != null && m_GameState.Phase != MatchPhase.Ended)
            {
                RetireExpiredExits();

                bool police = m_GameState.Phase == MatchPhase.DoubleKills;
                int cap = police ? ExtractionRules.MaxOpenExitsWhenPolice : ExtractionRules.MaxOpenExits;

                // Cuando cae la cana se abren todas las que se pueda de una: es el momento en que
                // todos quieren salir, y una sola salida seria una picadora de carne.
                int opened = 0;
                while (CountOpenExits() < cap && opened < cap)
                {
                    if (!OpenExit()) break;
                    opened++;
                    if (!police) break;
                }

                float wait = police ? 6f : ExtractionRules.ExitIntervalSeconds * Random.Range(0.75f, 1.25f);
                float until = Time.time + wait;
                while (Time.time < until)
                {
                    // Si cae la cana en el medio de la espera, no esperar al proximo ciclo.
                    if (!police && m_GameState.Phase == MatchPhase.DoubleKills) break;
                    yield return null;
                }
            }
        }

        bool OpenExit()
        {
            string name = null;
            if (!TryFindNamedExit(out var position, out name) && !TryFindExitSpot(out position)) return false;

            var zone = new ZoneState
            {
                Id = m_NextExitId++,
                Kind = ZoneKind.Extraction,
                Position = position,
                Radius = ExtractionRules.ExitRadius,
                ExpiresAt = NetworkTime.time + ExtractionRules.ExitOpenSeconds,
            };
            m_GameState.Zones.Add(zone);
            m_GameState.BroadcastRaidEvent(name != null ? $"Se abrió {name}" : "Se abrió una salida");
            Debug.Log($"[Extraccion] Salida {zone.Id} abierta en {zone.Position}.");
            return true;
        }

        int CountOpenExits()
        {
            int count = 0;
            foreach (var z in m_GameState.Zones)
                if (z.Kind == ZoneKind.Extraction && NetworkTime.time < z.ExpiresAt) count++;
            return count;
        }

        void RetireExpiredExits()
        {
            for (int i = m_GameState.Zones.Count - 1; i >= 0; i--)
            {
                var z = m_GameState.Zones[i];
                if (z.Kind == ZoneKind.Extraction && NetworkTime.time >= z.ExpiresAt)
                {
                    m_GameState.Zones.RemoveAt(i);
                }
            }
        }

        void RemoveAllExits()
        {
            for (int i = m_GameState.Zones.Count - 1; i >= 0; i--)
            {
                if (m_GameState.Zones[i].Kind == ZoneKind.Extraction)
                {
                    m_GameState.Zones.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// En el puerto las salidas son tres y tienen nombre (el porton, la lancha, el tren): se
        /// abre una de las que esten cerradas, al azar. Si el puerto no se armo, no hay.
        /// </summary>
        bool TryFindNamedExit(out Vector3 position, out string name)
        {
            position = default;
            name = null;
            if (!ArenaBuilder.TryGetPlayBounds(out var min, out var max)) return false;

            var exits = new List<ArenaLayout.PortExit>(ArenaLayout.PortExits(min, max, min.y));
            for (int i = exits.Count - 1; i >= 0; i--)
            {
                foreach (var z in m_GameState.Zones)
                {
                    if (z.Kind == ZoneKind.Extraction && NetworkTime.time < z.ExpiresAt &&
                        ExtractionLogic.FlatSqrDistance(z.Position, exits[i].Position) < 16f)
                    {
                        exits.RemoveAt(i);
                        break;
                    }
                }
            }

            while (exits.Count > 0)
            {
                int pick = Random.Range(0, exits.Count);
                if (SnapToNavMesh(exits[pick].Position, out position))
                {
                    name = exits[pick].Name;
                    return true;
                }

                exits.RemoveAt(pick);
            }

            return false;
        }

        bool TryFindExitSpot(out Vector3 position)
        {
            // Las salidas van sobre los puntos de spawn: estan en los bordes y sobre el NavMesh,
            // asi que una salida nunca queda en un lugar al que no se puede llegar.
            for (int attempt = 0; attempt < 16; attempt++)
            {
                Vector3 candidate;
                if (m_SpawnPoints.Length > 0)
                {
                    var point = m_SpawnPoints[Random.Range(0, m_SpawnPoints.Length)];
                    if (point == null) continue;
                    var jitter = Random.insideUnitCircle * 2f;
                    candidate = point.position + new Vector3(jitter.x, 0f, jitter.y);
                }
                else
                {
                    var offset = Random.insideUnitCircle.normalized * ExtractionRules.ExitSpread;
                    candidate = m_Centre + new Vector3(offset.x, 0f, offset.y);
                }

                bool tooClose = false;
                foreach (var z in m_GameState.Zones)
                {
                    if (z.Kind == ZoneKind.Extraction &&
                        ExtractionLogic.FlatSqrDistance(z.Position, candidate) <
                        ExtractionRules.ExitMinSeparation * ExtractionRules.ExitMinSeparation)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (tooClose) continue;

                if (!SnapToNavMesh(candidate, out position)) continue;
                return true;
            }

            position = default;
            return false;
        }

        // ── Botin ─────────────────────────────────────────────────────────────────────────────

        IEnumerator CoroLootRespawn()
        {
            var wait = new WaitForSeconds(ExtractionRules.LootRespawnSeconds);
            while (m_GameState != null && m_GameState.Phase != MatchPhase.Ended)
            {
                yield return wait;
                if (m_GameState.Loot.Count < ExtractionRules.MaxLootPiles)
                {
                    SpawnRandomLoot();
                }
            }
        }

        void SpawnRandomLoot()
        {
            bool port = ArenaBuilder.TryGetPlayBounds(out var min, out var max);
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector3 candidate;
                var sector = ArenaLayout.PortSector.Pasillo;
                if (port)
                {
                    // Por sector: el galpon del Capo tiene mas chance y mejor botin.
                    sector = ExtractionLogic.PickLootSector(Random.value);
                    ArenaLayout.SectorBox(min, max, sector, out var a, out var b);
                    candidate = new Vector3(Random.Range(a.x, b.x), min.y, Random.Range(a.z, b.z));
                }
                else
                {
                    var offset = Random.insideUnitCircle * ExtractionRules.LootSpread;
                    candidate = m_Centre + new Vector3(offset.x, 0f, offset.y);
                }

                bool tooClose = false;
                foreach (var l in m_GameState.Loot)
                {
                    if (ExtractionLogic.FlatSqrDistance(l.Position, candidate) <
                        ExtractionRules.LootMinSeparation * ExtractionRules.LootMinSeparation)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (tooClose || !SnapToNavMesh(candidate, out var position)) continue;

                var kind = ExtractionRules.RollKind(ExtractionLogic.SectorKindRoll(sector, Random.value));
                AddLoot(kind, position, ExtractionRules.RollValue(kind, Random.value));
                return;
            }
        }

        void AddLoot(LootKind kind, Vector3 position, int value)
        {
            if (value <= 0) return;

            // El tope cuenta todo, pero un bolso o el trapo nunca se pierden por el tope: si no
            // hay lugar, se va la pila de guita mas vieja.
            if (m_GameState.Loot.Count >= ExtractionRules.MaxLootPiles)
            {
                if (kind != LootKind.Bolso && kind != LootKind.Trapo) return;
                for (int i = 0; i < m_GameState.Loot.Count; i++)
                {
                    if (m_GameState.Loot[i].Kind == LootKind.Guita)
                    {
                        m_GameState.Loot.RemoveAt(i);
                        break;
                    }
                }
            }

            m_GameState.Loot.Add(new LootState
            {
                Id = m_NextLootId++,
                Kind = kind,
                Position = position,
                Value = value,
            });
        }

        static bool SnapToNavMesh(Vector3 candidate, out Vector3 position)
        {
            if (NavMesh.SamplePosition(candidate, out var hit, 4f, NavMesh.AllAreas))
            {
                position = hit.position + Vector3.up * 0.05f;
                return true;
            }

            position = default;
            return false;
        }

        // ── Tick ──────────────────────────────────────────────────────────────────────────────

        IEnumerator CoroTick()
        {
            var wait = new WaitForSeconds(ExtractionRules.TickSeconds);
            while (m_GameState != null)
            {
                yield return wait;

                if (m_GameState.Phase == MatchPhase.Ended)
                {
                    FinalizeRaid();
                    yield break;
                }

                TrackNpcs();

                // Durante el calentamiento no se levanta ni se sale: nada de lo que pase ahi
                // puede contar.
                if (m_GameState.Phase != MatchPhase.Normal && m_GameState.Phase != MatchPhase.DoubleKills)
                {
                    continue;
                }

                AnnouncePoliceOnce();
                TickPlayers(ExtractionRules.TickSeconds);
                CheckEmptyRaid();
            }
        }

        void AnnouncePoliceOnce()
        {
            if (m_PoliceAnnounced || m_GameState.Phase != MatchPhase.DoubleKills) return;
            m_PoliceAnnounced = true;
            m_GameState.BroadcastRaidEvent("¡Cae la cana! Se abren todas las salidas");
        }

        void TickPlayers(float dt)
        {
            for (int i = 0; i < m_GameState.Scores.Count; i++)
            {
                var entry = m_GameState.Scores[i];
                if (entry.Status != RaidStatus.InRaid) continue;

                var character = PlayerServerCharacter.GetPlayerServerCharacter(entry.ClientId);
                if (character == null || character.physicsWrapper == null) continue;
                if (character.LifeState != LifeState.Alive) continue;

                if (!m_Runners.TryGetValue(entry.ClientId, out var runner))
                {
                    runner = new Runner();
                    m_Runners[entry.ClientId] = runner;
                }

                var position = character.physicsWrapper.Transform.position;

                // Levantar: una pila por tick como mucho, la mas cercana.
                int pickup = ExtractionLogic.FindPickup(position, m_GameState.Loot, ExtractionRules.PickupRadius);
                if (pickup >= 0)
                {
                    var loot = m_GameState.Loot[pickup];
                    m_GameState.Loot.RemoveAt(pickup);
                    entry.Carried += loot.Value;

                    if (loot.Kind == LootKind.Trapo || loot.Kind == LootKind.Bolso && loot.Value >= 200)
                    {
                        m_GameState.BroadcastRaidEvent(
                            $"{entry.PlayerName} levantó {ExtractionRules.DisplayName(loot.Kind)} " +
                            $"({ExtractionRules.FormatMoney(loot.Value)})");
                    }
                }

                // Salir.
                bool inside = ExtractionLogic.IsInsideOpenExit(position, m_GameState.Zones, NetworkTime.time);
                bool hurt = runner.LastHitPoints >= 0 && character.HitPoints < runner.LastHitPoints;
                runner.LastHitPoints = character.HitPoints;

                // La gorra con visera acorta la espera; el resto de la ropa no la toca.
                float required = ExtractionRules.ExtractSeconds * character.WardrobeBonus.ExtractTime;
                bool done = ExtractionLogic.AdvanceExtraction(ref runner.ExtractProgress, inside, hurt, dt, required);
                entry.ExtractProgress = ExtractionLogic.ProgressPercent(runner.ExtractProgress, required);

                if (done)
                {
                    int banked = entry.Carried;
                    ExtractionLogic.ResolveExtracted(ref entry);
                    m_Runners.Remove(entry.ClientId);
                    character.ServerSetExtracted(true);
                    m_GameState.BroadcastRaidEvent(
                        $"{entry.PlayerName} salió con {ExtractionRules.FormatMoney(banked)}");
                }

                m_GameState.SetRaidState(entry.ClientId, entry.Carried, entry.Status, entry.ExtractProgress,
                    entry.Score);
            }
        }

        void CheckEmptyRaid()
        {
            m_EntryScratch.Clear();
            for (int i = 0; i < m_GameState.Scores.Count; i++) m_EntryScratch.Add(m_GameState.Scores[i]);

            if (m_EntryScratch.Count == 0 || !ExtractionLogic.ShouldEndRaid(m_EntryScratch))
            {
                m_EmptySince = -1f;
                return;
            }

            if (m_EmptySince < 0f)
            {
                m_EmptySince = Time.time;
                return;
            }

            if (Time.time - m_EmptySince >= ExtractionRules.EmptyRaidGrace)
            {
                Debug.Log("[Extraccion] No queda nadie adentro: se termina la incursion.");
                m_GameState.EndMatchEarly();
            }
        }

        /// <summary>
        /// Sigue a los NPC vivos para soltar botin donde caen. El mensaje de muerte no trae la
        /// posicion, y el NPC se destruye poco despues, asi que se guarda la ultima conocida.
        /// </summary>
        void TrackNpcs()
        {
            m_SeenThisTick.Clear();

            foreach (var identity in NetworkServer.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent(out ServerCharacter character)) continue;
                if (!character.IsNpc || character.physicsWrapper == null) continue;

                uint id = identity.netId;
                if (character.LifeState == LifeState.Alive)
                {
                    m_SeenThisTick.Add(id);
                    m_LiveNpcs[id] = (character.physicsWrapper.Transform.position, character.CharacterType);
                }
            }

            m_Gone.Clear();
            foreach (var id in m_LiveNpcs.Keys)
            {
                if (!m_SeenThisTick.Contains(id)) m_Gone.Add(id);
            }

            foreach (var id in m_Gone)
            {
                var (position, type) = m_LiveNpcs[id];
                m_LiveNpcs.Remove(id);
                OnNpcDown(position, type);
            }
        }

        void OnNpcDown(Vector3 position, CharacterTypeEnum type)
        {
            if (m_GameState.Phase != MatchPhase.Normal && m_GameState.Phase != MatchPhase.DoubleKills) return;

            if (type == CharacterTypeEnum.ImpBoss)
            {
                AddLoot(LootKind.Trapo, position, ExtractionRules.BaseValue(LootKind.Trapo));
                m_GameState.BroadcastRaidEvent("¡Cayó el Capo! Su trapo quedó en el piso");
                return;
            }

            if (Random.value < ExtractionRules.NpcDropChance)
            {
                AddLoot(LootKind.Guita, position, ExtractionRules.RollValue(LootKind.Guita, Random.value));
            }
        }

        static Vector3 Centroid(Transform[] points)
        {
            var sum = Vector3.zero;
            int counted = 0;
            foreach (var point in points)
            {
                if (point == null) continue;
                sum += point.position;
                counted++;
            }

            return counted == 0 ? Vector3.zero : sum / counted;
        }
    }
}
