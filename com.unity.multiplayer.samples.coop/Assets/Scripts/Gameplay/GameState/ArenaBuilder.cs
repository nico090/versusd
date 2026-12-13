using System.Collections.Generic;
using Mirror;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects;

namespace VersusD.Gameplay.GameState
{
    /// <summary>
    /// Reemplaza la arena de la escena por la del modo: esconde la vieja, arma la nueva con el
    /// plano de <see cref="ArenaLayout"/> y vuelve a hornear la navegacion sobre ella.
    /// </summary>
    /// <remarks>
    /// <para><b>Corre en el servidor y en cada cliente, por separado.</b> El servidor lo necesita
    /// porque el movimiento es suyo (NavMeshAgent) y los proyectiles chocan con las paredes; el
    /// cliente, para ver el mapa y para que la camara y los efectos choquen con lo mismo. Los dos
    /// llegan al mismo plano porque el plano sale solo del modo y de datos de la escena que ambos
    /// tienen (los bordes de la navegacion horneada, los puntos de aparicion). Nada viaja por red.</para>
    ///
    /// <para><b>Una vez por escena.</b> En un host (servidor y cliente en el mismo proceso) lo
    /// pide primero el servidor; el cliente ve que ya esta y no hace nada.</para>
    ///
    /// <para>La escena original no se toca en disco: lo viejo se apaga (renderers y colliders) y
    /// lo nuevo vive mientras dure la escena. Lo que tenga un <see cref="NetworkIdentity"/> no se
    /// apaga: es del juego, no del decorado.</para>
    /// </remarks>
    public static class ArenaBuilder
    {
        public const string ArenaScene = "BossRoom";

        static readonly HashSet<int> s_Built = new HashSet<int>();

        /// <summary>
        /// Lo que agrega cada lado despues de armar las colisiones: el cliente le pone cara a las
        /// piezas (<c>ClientArenaVisuals</c>). Null en el servidor dedicado.
        /// </summary>
        public static System.Action<Transform, GameMode, List<ArenaLayout.Piece>> DressPieces;

        static bool s_HasBounds;
        static Vector3 s_Min, s_Max;

        /// <summary>
        /// Las esquinas de la zona jugable. Despues de armar la arena salen del plano (la
        /// navegacion nueva queda un poco mas chica por el radio del agente, y servidor y
        /// cliente tienen que ubicar los arcos en el mismo lugar); antes, de la navegacion.
        /// </summary>
        public static bool TryGetPlayBounds(out Vector3 min, out Vector3 max)
        {
            if (s_HasBounds)
            {
                min = s_Min;
                max = s_Max;
                return true;
            }

            var triangulation = NavMesh.CalculateTriangulation();
            if (triangulation.vertices == null || triangulation.vertices.Length == 0)
            {
                min = max = Vector3.zero;
                return false;
            }

            min = max = triangulation.vertices[0];
            foreach (var v in triangulation.vertices)
            {
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }

            return true;
        }

        /// <summary>True si la arena de esta escena ya se armo.</summary>
        public static bool IsBuilt(Scene scene) => scene.IsValid() && s_Built.Contains(scene.handle);

        /// <summary>Arma la arena del modo en <paramref name="scene"/>. No hace nada si ya esta.</summary>
        public static bool Build(Scene scene, GameMode mode)
        {
            if (!scene.IsValid() || scene.name != ArenaScene || !s_Built.Add(scene.handle))
            {
                return false;
            }

            // Los bordes salen de la navegacion horneada, antes de borrarla.
            var triangulation = NavMesh.CalculateTriangulation();
            if (triangulation.vertices == null || triangulation.vertices.Length == 0)
            {
                Debug.LogWarning("[Arena] No hay navegacion horneada: queda la arena de la escena.");
                return false;
            }

            Vector3 min = triangulation.vertices[0], max = min;
            foreach (var v in triangulation.vertices)
            {
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }

            // La altura del piso sale de los puntos de aparicion. La caja de la navegacion vieja
            // va de lo mas bajo a lo mas alto de la arena de BossRoom: su "medio" puede quedar
            // metros arriba del piso nuevo, y todo lo que se ubique desde ahi (el medio de la
            // cancha, los arcos) no encuentra piso y cae en otro lado.
            KeepClearPoints(scene, min, max, out float floorY);
            min.y = max.y = floorY;

            if (mode == GameMode.Football)
            {
                FitPitch(scene, ref min, ref max);
            }
            else if (mode == GameMode.Extraction)
            {
                FitPort(scene, min, max, floorY);
            }

            s_Min = min;
            s_Max = max;
            s_HasBounds = true;
            SceneManager.sceneUnloaded -= Forget;
            SceneManager.sceneUnloaded += Forget;

            var keepClear = KeepClearPoints(scene, min, max, out floorY);
            var pieces = ArenaLayout.Generate(mode, min, max, floorY, keepClear);

            HideOldArena(scene);

            var root = new GameObject($"Arena_{mode}");
            SceneManager.MoveGameObjectToScene(root, scene);

            int ground = LayerMask.NameToLayer("Ground");
            int environment = LayerMask.NameToLayer("Environment");

            foreach (var piece in pieces)
            {
                if (!piece.Solid && piece.Kind != ArenaLayout.Kind.Floor) continue;

                var go = new GameObject(piece.Kind.ToString());
                go.transform.SetParent(root.transform, false);
                go.transform.position = piece.Position + Vector3.up * piece.Size.y * 0.5f;
                go.transform.rotation = Quaternion.Euler(0f, piece.Yaw, 0f);
                go.layer = piece.Kind == ArenaLayout.Kind.Floor ? Mathf.Max(0, ground) : Mathf.Max(0, environment);

                var box = go.AddComponent<BoxCollider>();
                box.size = piece.Size;

                if (piece.Kind != ArenaLayout.Kind.Floor)
                {
                    // Lo solido no se camina, ni por arriba: si no, la navegacion arma islas
                    // sobre los contenedores y un botin o una zona puede aparecer ahi.
                    var modifier = go.AddComponent<NavMeshModifier>();
                    modifier.overrideArea = true;
                    modifier.area = 1; // Not Walkable
                }
            }

            Rebake(root);

            DressPieces?.Invoke(root.transform, mode, pieces);

            Debug.Log($"[Arena] {mode}: {pieces.Count} piezas, piso a {floorY:0.00}.");
            return true;
        }

        static void Forget(Scene scene)
        {
            if (!s_Built.Remove(scene.handle)) return;
            s_HasBounds = false;
        }

        /// <summary>
        /// Lo que el juego necesita libre: donde aparecen jugadores y enemigos, el medio (ahi
        /// cae el Referi si no hay marcador) y los dos arcos. La altura del piso sale de los
        /// puntos de aparicion de los jugadores, que estan parados sobre el.
        /// </summary>
        static List<Vector3> KeepClearPoints(Scene scene, Vector3 min, Vector3 max, out float floorY)
        {
            var points = new List<Vector3>();
            float ySum = 0f;
            int yCount = 0;

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var state in root.GetComponentsInChildren<ServerBossRoomState>(true))
                {
                    foreach (var spawn in state.PlayerSpawnPoints)
                    {
                        if (spawn == null) continue;
                        points.Add(spawn.position);
                        ySum += spawn.position.y;
                        yCount++;
                    }
                }

                foreach (var spawner in root.GetComponentsInChildren<ServerWaveSpawner>(true))
                {
                    foreach (var spawn in spawner.SpawnPositions)
                    {
                        if (spawn != null) points.Add(spawn.position);
                    }
                }
            }

            var marker = GameObject.Find(DeathmatchRules.BossSpawnPointName);
            if (marker != null) points.Add(marker.transform.position);

            points.Add((min + max) * 0.5f);
            FootballLogic.PlaceGoals(min, max, out var goalA, out var goalB);
            points.Add(goalA);
            points.Add(goalB);

            floorY = yCount > 0 ? ySum / yCount : min.y;
            return points;
        }

        /// <summary>
        /// Achica la zona jugable a una cancha de medida fija, centrada donde aparecen los
        /// jugadores, y mete adentro todo lo que tiene que estar adentro.
        /// </summary>
        /// <remarks>
        /// <para>La arena de BossRoom es mucho mas grande que una cancha: usada entera, los arcos
        /// quedan tan lejos que no se ven uno desde el otro y una jugada no llega nunca.</para>
        ///
        /// <para>Los puntos de aparicion de jugadores y enemigos estan repartidos por la arena
        /// vieja, asi que se los corre hacia adentro. Se mueven los Transform de la escena: el
        /// servidor aparece a cada uno ahi, y en el cliente el mismo calculo da el mismo
        /// resultado porque parte de la misma escena.</para>
        /// </remarks>
        static void FitPitch(Scene scene, ref Vector3 min, ref Vector3 max)
        {
            var anchors = Anchors(scene, out var playerCentre, out bool hasPlayers);
            var size = max - min;
            bool longX = size.x >= size.z;

            var half = longX
                ? new Vector3(FootballRules.PitchLength * 0.5f, 0f, FootballRules.PitchWidth * 0.5f)
                : new Vector3(FootballRules.PitchWidth * 0.5f, 0f, FootballRules.PitchLength * 0.5f);
            half.x = Mathf.Min(half.x, size.x * 0.5f);
            half.z = Mathf.Min(half.z, size.z * 0.5f);

            var centre = hasPlayers ? playerCentre : (min + max) * 0.5f;
            centre.x = Mathf.Clamp(centre.x, min.x + half.x, max.x - half.x);
            centre.z = Mathf.Clamp(centre.z, min.z + half.z, max.z - half.z);
            centre.y = min.y;

            min = centre - half;
            max = centre + half;

            float margin = FootballRules.PitchSpawnMargin;
            foreach (var anchor in anchors)
            {
                var p = anchor.position;
                p.x = Mathf.Clamp(p.x, min.x + margin, max.x - margin);
                p.z = Mathf.Clamp(p.z, min.z + margin, max.z - margin);
                p.y = Mathf.Max(p.y, min.y);
                anchor.position = p;
            }

            Debug.Log($"[Arena] Cancha de {max.x - min.x:0} x {max.z - min.z:0} m, medio {centre}.");
        }

        /// <summary>
        /// El puerto tiene sus propios lugares de aparicion: jugadores sobre los pasillos,
        /// enemigos en el muelle y el playon, y el marcador del medio adentro del galpon del Capo.
        /// Si no, los puntos de la escena vieja agujerean galpones y contenedores.
        /// </summary>
        static void FitPort(Scene scene, Vector3 min, Vector3 max, float floorY)
        {
            var players = ArenaLayout.PortSpawnSpots(min, max, floorY);
            var npcs = ArenaLayout.PortNpcSpots(min, max, floorY);
            int p = 0, n = 0;

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var state in root.GetComponentsInChildren<ServerBossRoomState>(true))
                {
                    foreach (var spawn in state.PlayerSpawnPoints)
                    {
                        if (spawn != null) spawn.position = players[p++ % players.Length];
                    }
                }

                foreach (var spawner in root.GetComponentsInChildren<ServerWaveSpawner>(true))
                {
                    foreach (var spawn in spawner.SpawnPositions)
                    {
                        if (spawn == null) continue;
                        // Corridos de a poco, para que dos enemigos no salgan uno encima del otro.
                        var at = npcs[n % npcs.Length] + new Vector3((n / npcs.Length) * 1.5f, 0f, 0f);
                        spawn.position = at;
                        n++;
                    }
                }
            }

            var marker = GameObject.Find(DeathmatchRules.BossSpawnPointName);
            if (marker != null)
            {
                var centre = (min + max) * 0.5f;
                marker.transform.position = new Vector3(centre.x, floorY, centre.z);
            }

            Debug.Log($"[Arena] Puerto: {p} puntos de jugador y {n} de enemigos reubicados.");
        }

        /// <summary>Los puntos de aparicion de la escena (jugadores, enemigos y el Referi).</summary>
        static List<Transform> Anchors(Scene scene, out Vector3 playerCentre, out bool hasPlayers)
        {
            var anchors = new List<Transform>();
            var sum = Vector3.zero;
            int count = 0;

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var state in root.GetComponentsInChildren<ServerBossRoomState>(true))
                {
                    foreach (var spawn in state.PlayerSpawnPoints)
                    {
                        if (spawn == null) continue;
                        anchors.Add(spawn);
                        sum += spawn.position;
                        count++;
                    }
                }

                foreach (var spawner in root.GetComponentsInChildren<ServerWaveSpawner>(true))
                {
                    foreach (var spawn in spawner.SpawnPositions)
                    {
                        if (spawn != null) anchors.Add(spawn);
                    }
                }
            }

            var marker = GameObject.Find(DeathmatchRules.BossSpawnPointName);
            if (marker != null) anchors.Add(marker.transform);

            hasPlayers = count > 0;
            playerCentre = hasPlayers ? sum / count : Vector3.zero;
            return anchors;
        }

        /// <summary>Apaga el decorado de la escena: lo que se ve y lo que choca.</summary>
        static void HideOldArena(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.GetComponentInParent<NetworkIdentity>(true) != null) continue;
                    if (renderer.GetComponentInParent<Canvas>(true) != null) continue;

                    renderer.enabled = false;
                    foreach (var collider in renderer.GetComponents<Collider>())
                    {
                        if (!collider.isTrigger) collider.enabled = false;
                    }
                }

                // Paredes invisibles sin renderer (bordes de colision sueltos) tambien se van.
                foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                {
                    if (collider.isTrigger || collider.GetComponent<Renderer>() != null) continue;
                    if (collider.GetComponentInParent<NetworkIdentity>(true) != null) continue;
                    collider.enabled = false;
                }

                foreach (var terrain in root.GetComponentsInChildren<Terrain>(true))
                {
                    terrain.enabled = false;
                }
            }
        }

        /// <summary>
        /// Borra la navegacion horneada de la escena y hornea la del mapa nuevo. Los agentes que
        /// ya estaban parados (enemigos de la escena) pierden el piso al borrarse; se los vuelve
        /// a apoyar en el punto navegable mas cercano.
        /// </summary>
        static void Rebake(GameObject root)
        {
            NavMesh.RemoveAllNavMeshData();

            var surface = root.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.agentTypeID = NavMesh.GetSettingsByIndex(0).agentTypeID;
            surface.BuildNavMesh();

            foreach (var agent in Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
            {
                if (agent == null || !agent.enabled) continue;
                var at = agent.transform.position;
                agent.enabled = false;
                agent.enabled = true;
                if (NavMesh.SamplePosition(at, out var hit, 10f, NavMesh.AllAreas)) agent.Warp(hit.position);
            }
        }
    }
}
