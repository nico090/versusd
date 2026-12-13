using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameState;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Cambia el decorado de la arena segun el modo: <b>futbol</b> = cancha con franjas y la cuadra
    /// de Caminito; <b>todos contra todos</b> = potrero de tierra con paredones de ladrillo y
    /// grafitis; <b>extraccion</b> = el puerto de La Boca de noche, adoquines y contenedores.
    /// En la cancha, el pasto de la noche pasa a cesped con franjas de corte,
    /// las rocas pasan a fachadas de chapa pintadas como las casas de Caminito, el cofre a un
    /// trofeo dorado, y la luz a la de un partido de noche.
    /// </summary>
    /// <remarks>
    /// <para>En runtime y del lado del cliente, con <see cref="MaterialPropertyBlock"/>: no toca
    /// la escena ni un material en disco. La escena (<c>BossRoom.unity</c>) y sus prefabs son del
    /// pack Brawl Arena; editarlos con el Editor abierto no llega al build, y esto en cambio anda
    /// en cualquier build, WebGL incluido, y se deshace solo al salir de la escena.</para>
    ///
    /// <para>Solo toca lo que ya estaba en la escena cuando cargo: se toma la lista en
    /// <c>sceneLoaded</c>, antes de que existan los personajes, el botin o el estadio armado en
    /// codigo. Lo que tenga un <see cref="NetworkIdentity"/> arriba se saltea igual.</para>
    ///
    /// <para>El pasto es <c>URP/Unlit</c> y las rocas <c>URP/Lit</c>, las dos con color plano y
    /// sin textura: pisar <c>_BaseColor</c> alcanza para cambiarlas del todo. Las franjas salen de
    /// pintar cada baldosa segun su posicion a lo largo de la cancha, sin textura nueva.</para>
    /// </remarks>
    public class ClientArenaRestyle : MonoBehaviour
    {
        const string k_ArenaScene = "BossRoom";

        /// <summary>
        /// Escenas con decorado 3D propio: la arena, y los fondos de la eleccion de personaje y
        /// de los resultados (piramides y piedras del estilo egipcio, que pasan a fachadas).
        /// </summary>
        static readonly HashSet<string> k_Scenes = new HashSet<string> { "BossRoom", "CharSelect", "PostGame" };

        static readonly int k_RimColor = Shader.PropertyToID("_RimColor");

        /// <summary>Ancho de cada franja de corte del cesped, en metros.</summary>
        const float k_StripeWidth = 4f;

        /// <summary>Tamano de cada "casa" pintada de un mismo color en las paredes.</summary>
        const float k_FacadeBlock = 3.5f;

        static readonly Color k_GrassLight = new Color(0.20f, 0.62f, 0.22f);
        static readonly Color k_GrassDark = new Color(0.14f, 0.50f, 0.17f);

        /// <summary>Los colores de las fachadas de Caminito, La Boca.</summary>
        static readonly Color[] k_Facades =
        {
            new Color(0.10f, 0.32f, 0.78f), // azul cobalto
            new Color(1f, 0.80f, 0.10f),    // amarillo girasol
            new Color(0.88f, 0.18f, 0.15f), // rojo bermellon
            new Color(0.13f, 0.56f, 0.33f), // verde puerta
            new Color(0.20f, 0.76f, 0.82f), // turquesa
            new Color(0.96f, 0.38f, 0.55f), // rosa
            new Color(1f, 0.56f, 0.10f),    // naranja
        };

        // ── Potrero (todos contra todos): tierra, pasto pelado y paredones de ladrillo ──────

        static readonly Color[] k_PotreroGround =
        {
            new Color(0.52f, 0.38f, 0.24f), // tierra
            new Color(0.44f, 0.31f, 0.19f), // tierra pisada
            new Color(0.38f, 0.50f, 0.21f), // pasto pelado
        };

        static readonly Color[] k_Ladrillo =
        {
            new Color(0.62f, 0.26f, 0.18f),
            new Color(0.54f, 0.22f, 0.15f),
            new Color(0.70f, 0.34f, 0.22f),
        };

        /// <summary>Uno de cada tantos bloques del paredon lleva un grafiti de color.</summary>
        static readonly Color[] k_Grafiti =
        {
            new Color(0.20f, 0.80f, 0.86f),
            new Color(0.96f, 0.38f, 0.55f),
            new Color(1f, 0.82f, 0.12f),
        };

        // ── Puerto (extraccion): adoquines y contenedores, de noche ───────────────────────────

        static readonly Color[] k_Adoquin =
        {
            new Color(0.36f, 0.36f, 0.38f),
            new Color(0.30f, 0.30f, 0.33f),
            new Color(0.42f, 0.41f, 0.40f),
        };

        static readonly Color[] k_Contenedores =
        {
            new Color(0.55f, 0.22f, 0.12f), // oxido
            new Color(0.12f, 0.30f, 0.58f), // azul naviera
            new Color(0.15f, 0.42f, 0.30f), // verde
            new Color(0.85f, 0.42f, 0.12f), // naranja
            new Color(0.50f, 0.52f, 0.55f), // gris
        };

        /// <summary>El decorado: uno por modo de juego.</summary>
        enum Look
        {
            /// <summary>Futbol: cancha con franjas y la cuadra de Caminito alrededor.</summary>
            Cancha,

            /// <summary>Todos contra todos: potrero de barrio.</summary>
            Potrero,

            /// <summary>Extraccion: el puerto de La Boca de noche.</summary>
            Puerto,
        }

        static Look LookFor(GameMode mode) =>
            mode == GameMode.Extraction ? Look.Puerto
            : mode == GameMode.Deathmatch ? Look.Potrero
            : Look.Cancha;

        /// <summary>Cuanto se espera a saber el modo antes de pintar igual, como cancha.</summary>
        const float k_ModeWaitSeconds = 6f;

        readonly List<Renderer> m_Pending = new List<Renderer>();
        Scene m_PendingScene;
        float m_PendingSince;

        static readonly Color k_Trophy = new Color(1f, 0.78f, 0.22f);
        static readonly Color k_Chapa = new Color(0.78f, 0.80f, 0.84f);

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int k_Color = Shader.PropertyToID("_Color");

        static ClientArenaRestyle s_Instance;

        MaterialPropertyBlock m_Block;

        public static void Install()
        {
            if (s_Instance != null)
            {
                return;
            }

            var host = new GameObject(nameof(ClientArenaRestyle));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<ClientArenaRestyle>();
        }

        void Awake()
        {
            m_Block = new MaterialPropertyBlock();
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (s_Instance == this) s_Instance = null;
        }

        /// <summary>La arena que falta reemplazar por la del modo, si hay.</summary>
        Scene m_ArenaToBuild;

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // El servidor dedicado no dibuja nada.
            if (!k_Scenes.Contains(scene.name) || Application.isBatchMode) return;

            // La lista se toma ahora, antes de que existan personajes, botin o estadio.
            m_Pending.Clear();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;
                    // Los personajes (los de la eleccion incluidos) los viste ClientBarraTint.
                    if (renderer is SkinnedMeshRenderer) continue;
                    if (renderer.GetComponentInParent<NetworkIdentity>(true) != null) continue;
                    m_Pending.Add(renderer);
                }
            }

            m_PendingScene = scene;
            m_PendingSince = Time.unscaledTime;
            m_ArenaToBuild = scene.name == k_ArenaScene ? scene : default;

            // Los fondos de los menus no tienen modo: van con la cuadra de Caminito ya.
            if (scene.name != k_ArenaScene) Apply(Look.Cancha);
        }

        /// <summary>
        /// La arena espera a saber el modo, que llega con el estado de la partida, para elegir
        /// el decorado. Si tarda, se pinta como cancha y listo.
        /// </summary>
        void Update()
        {
            if (m_Pending.Count == 0 && !m_ArenaToBuild.IsValid()) return;

            var state = FindAnyObjectByType<NetworkGameState>();

            // La arena del modo reemplaza a la de la escena, aunque el pintado ya haya caido al
            // plan B por tiempo. En un host ya la armo el servidor y esto no hace nada.
            if (m_ArenaToBuild.IsValid() && state != null && state.netId != 0)
            {
                GameState.ArenaBuilder.Build(m_ArenaToBuild, state.Mode);
                m_ArenaToBuild = default;
            }

            if (m_Pending.Count == 0) return;

            if (state != null && state.netId != 0)
            {
                Apply(LookFor(state.Mode));
            }
            else if (Time.unscaledTime - m_PendingSince > k_ModeWaitSeconds)
            {
                Apply(Look.Cancha);
            }
        }

        void Apply(Look look)
        {
            var axis = PitchAxis();
            int painted = 0;
            foreach (var renderer in m_Pending)
            {
                if (renderer != null && Paint(renderer, axis, look)) painted++;
            }

            m_Pending.Clear();
            if (m_PendingScene.IsValid() && m_PendingScene.name == k_ArenaScene) LightTheMatch(m_PendingScene, look);
            Debug.Log($"[Cancha] Escena {m_PendingScene.name} pintada como {look}: {painted} piezas.");
        }

        /// <summary>El eje largo de la zona caminable: las franjas cruzan la cancha a lo ancho.</summary>
        static Vector3 PitchAxis()
        {
            var triangulation = NavMesh.CalculateTriangulation();
            if (triangulation.vertices == null || triangulation.vertices.Length == 0) return Vector3.right;

            Vector3 min = triangulation.vertices[0], max = min;
            foreach (var v in triangulation.vertices)
            {
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }

            return max.x - min.x >= max.z - min.z ? Vector3.right : Vector3.forward;
        }

        bool Paint(Renderer renderer, Vector3 axis, Look look)
        {
            var materials = renderer.sharedMaterials;
            if (materials == null || materials.Length == 0) return false;

            bool any = false;
            var centre = renderer.bounds.center;

            for (int slot = 0; slot < materials.Length; slot++)
            {
                var material = materials[slot];
                if (material == null) continue;

                // Textos 3D y similares tienen su propio shader y su propio color; el shader toon
                // de los personajes (el unico con _RimColor) tampoco se toca aca.
                if (material.shader != null && material.shader.name.Contains("TextMeshPro")) continue;
                if (material.HasProperty(k_RimColor)) continue;

                int property = material.HasProperty(k_BaseColor) ? k_BaseColor
                    : material.HasProperty(k_Color) ? k_Color : -1;
                if (property < 0) continue;

                var colour = ColourFor(material.name, renderer.name, centre, axis, material.GetColor(property), look);

                renderer.GetPropertyBlock(m_Block, slot);
                m_Block.SetColor(property, colour);
                renderer.SetPropertyBlock(m_Block, slot);
                any = true;
            }

            return any;
        }

        static Color ColourFor(string material, string renderer, Vector3 at, Vector3 axis, Color original, Look look)
        {
            string name = (material + " " + renderer).ToLowerInvariant();
            bool ground = name.Contains("grass") || name.Contains("ground") || name.Contains("floor");

            if (look == Look.Potrero && !IsProp(name))
            {
                if (ground) return Pick(k_PotreroGround, at, 2.5f);
                // Paredon: ladrillo, y cada tanto un bloque con grafiti.
                uint h = Hash(at, k_FacadeBlock);
                return h % 5 == 0 ? k_Grafiti[(h / 5) % (uint)k_Grafiti.Length] : k_Ladrillo[h % (uint)k_Ladrillo.Length];
            }

            if (look == Look.Puerto && !IsProp(name))
            {
                return ground ? Pick(k_Adoquin, at, 1.5f) : Pick(k_Contenedores, at, k_FacadeBlock);
            }

            if (ground)
            {
                // Franjas de corte: cada baldosa, segun en que franja cae a lo largo de la cancha.
                int stripe = Mathf.FloorToInt(Vector3.Dot(at, axis) / k_StripeWidth);
                return (stripe & 1) == 0 ? k_GrassLight : k_GrassDark;
            }

            if (name.Contains("chest") || name.Contains("gold") || name.Contains("crystal"))
            {
                return k_Trophy;
            }

            if (name.Contains("door") || name.Contains("metal") || name.Contains("iron"))
            {
                return k_Chapa;
            }

            // Todo lo demas (rocas, paredes, columnas): fachadas pintadas. Cada bloque de unos
            // metros es una "casa" de un color, como una cuadra de Caminito.
            var facade = Pick(k_Facades, at, k_FacadeBlock);
            return new Color(facade.r, facade.g, facade.b, original.a);
        }

        /// <summary>Los objetos sueltos (cofre, puertas) se pintan igual en los tres decorados.</summary>
        static bool IsProp(string name) =>
            name.Contains("chest") || name.Contains("gold") || name.Contains("crystal") ||
            name.Contains("door") || name.Contains("metal") || name.Contains("iron");

        static Color Pick(Color[] palette, Vector3 at, float cell) => palette[Hash(at, cell) % (uint)palette.Length];

        /// <summary>Un numero estable por celda de <paramref name="cell"/> metros.</summary>
        static uint Hash(Vector3 at, float cell)
        {
            var c = new Vector3Int(Mathf.FloorToInt(at.x / cell), Mathf.FloorToInt(at.y / cell),
                Mathf.FloorToInt(at.z / cell));
            uint h = (uint)(c.x * 73856093 ^ c.y * 19349663 ^ c.z * 83492791);
            h ^= h >> 13;
            h *= 0x5bd1e995;
            h ^= h >> 15;
            return h;
        }

        /// <summary>
        /// La luz de cada mapa (docs/ARTE.md): sol calido bajo de costado en el Potrero,
        /// reflectores blancos en el Estadio, faroles naranja sobre azul noche en el Puerto. Los
        /// reflectores y faroles propiamente dichos los ponen <see cref="ClientStadiumVisuals"/> y
        /// <see cref="ClientArenaVisuals"/>.
        /// </summary>
        /// <remarks>
        /// <para>Tres cosas de la escena vieja estaban tirando todo para abajo:</para>
        /// <list type="bullet">
        /// <item>Las sondas de luz horneadas son las del calabozo de BossRoom. Todo lo que se
        /// mueve o se arma en runtime (personajes, el mapa nuevo) toma su luz de ahi: oscura y
        /// verdosa. Se sacan, y todo pasa a tomar el ambiente de aca.</item>
        /// <item>El ambiente es de tres colores (cielo, horizonte, piso) y antes solo se tocaba el
        /// del cielo: el horizonte quedaba azul oscuro y el piso marron, que es la luz que le pega
        /// de costado a un personaje.</item>
        /// <item>El sol era verde agua, a 0,7 y sin sombras: sin sombra nada se apoya en el piso.</item>
        /// </list>
        /// </remarks>
        static void LightTheMatch(Scene scene, Look look)
        {
            LightmapSettings.lightProbes = null;

            Color sun, sky, equator, ground;
            float intensity, elevation, heading;
            switch (look)
            {
                case Look.Potrero:
                    sun = new Color(1f, 0.84f, 0.62f);
                    sky = new Color(0.62f, 0.66f, 0.78f);
                    equator = new Color(0.62f, 0.52f, 0.42f);
                    ground = new Color(0.36f, 0.28f, 0.20f);
                    intensity = 1.25f;
                    elevation = 32f;   // tarde: sol bajo, sombras largas
                    heading = -40f;
                    break;
                case Look.Puerto:
                    sun = new Color(0.62f, 0.72f, 1f);
                    sky = new Color(0.22f, 0.30f, 0.50f);
                    equator = new Color(0.30f, 0.30f, 0.40f);
                    ground = new Color(0.16f, 0.15f, 0.18f);
                    intensity = 0.7f;
                    elevation = 50f;   // luna: fria y mas debil, la calidez la ponen los faroles
                    heading = 25f;
                    break;
                default:
                    sun = new Color(1f, 0.97f, 0.92f);
                    sky = new Color(0.55f, 0.60f, 0.72f);
                    equator = new Color(0.50f, 0.52f, 0.56f);
                    ground = new Color(0.26f, 0.32f, 0.24f);  // rebote del pasto
                    intensity = 1.15f;
                    elevation = 62f;   // reflectores altos: sombras cortas
                    heading = 10f;
                    break;
            }

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;

            // Bruma solo en el muelle, del azul noche de la UI: esconde el fondo y da profundidad.
            RenderSettings.fog = look == Look.Puerto;
            if (RenderSettings.fog)
            {
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogColor = new Color(0.06f, 0.10f, 0.20f);
                RenderSettings.fogDensity = 0.012f;
            }

            Light main = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                {
                    if (light.type != LightType.Directional) continue;
                    if (main == null) main = light;
                    else light.enabled = false; // un solo sol: dos dan doble sombra
                }
            }

            if (main == null)
            {
                main = new GameObject("Sol").AddComponent<Light>();
                SceneManager.MoveGameObjectToScene(main.gameObject, scene);
                main.type = LightType.Directional;
            }

            main.enabled = true;
            main.color = sun;
            main.intensity = intensity;
            main.transform.rotation = Quaternion.Euler(elevation, heading, 0f);
            main.shadows = LightShadows.Soft;
            main.shadowStrength = look == Look.Puerto ? 0.5f : 0.7f;
            RenderSettings.sun = main;
        }
    }
}
