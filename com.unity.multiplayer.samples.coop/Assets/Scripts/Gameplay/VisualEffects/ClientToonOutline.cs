using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using VersusD.Gameplay.GameplayObjects.Character;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Cliente: el acabado de dibujo animado. A cada personaje, prop y pieza de escenario le pasa
    /// los materiales a <c>VersusD/Toon</c> con el detalle de superficie prendido (tela, madera,
    /// chapa, piedra, pasto: se calcula en el mismo dibujado, no es una capa aparte) y le suma un
    /// material de contorno (<c>VersusD/Contorno</c>, casco invertido). Ademas prende el
    /// antialiasing de la camara.
    /// </summary>
    /// <remarks>
    /// <para>Los modelos son low-poly con aristas duras: inflar por la normal de cada cara abre el
    /// contorno en cada esquina. Por eso cada malla se clona una vez con la normal suavizada
    /// guardada en el tangente (el skinning la mueve igual que la normal; el shader toon de los
    /// personajes no usa tangentes) y la posicion de reposo en TEXCOORD3, para que la trama de la
    /// tela acompañe la animacion en vez de nadar sobre el cuerpo.</para>
    ///
    /// <para>Todo en runtime y sin tocar assets: los materiales se agregan al arreglo del renderer
    /// (que es de la instancia) y la malla clonada vive en memoria. Un material extra se dibuja
    /// sobre el ultimo submesh, que en estos modelos es el unico.</para>
    ///
    /// <para>Costo: cada objeto se dibuja dos veces (el cuerpo y el casco del contorno). El
    /// contorno por casco no tiene forma de salir gratis; lo que si se evita es una tercera pasada
    /// para el detalle. En celular y navegador el escenario va sin contorno ni detalle: los
    /// personajes y lo que tienen en la mano lo conservan, porque es lo que se mira.</para>
    ///
    /// <para>Con sigilo se saca el contorno: delataria al personaje translucido.</para>
    /// </remarks>
    public class ClientToonOutline : MonoBehaviour
    {
        const float k_ScanSeconds = 0.5f;
        const float k_WorldScanSeconds = 3f;
        const int k_MaxVertices = 25000;
        const float k_MaxOutlineSize = 30f;

        enum Kind { Tela = 0, Madera = 1, Chapa = 2, Piedra = 3, Pasto = 4, Grano = 5 }

        /// <summary>Que detalle lleva un renderer: tipo, coordenadas y fuerza.</summary>
        readonly struct Detail
        {
            public readonly Kind Kind;
            public readonly int Space;
            public readonly float Strength;

            public Detail(Kind kind, int space, float strength)
            {
                Kind = kind;
                Space = space;
                Strength = strength;
            }
        }

        static Shader s_OutlineShader;
        static Material s_Outline, s_OutlineWorld;
        static bool s_Detail;
        static readonly Dictionary<Mesh, Mesh> s_Smoothed = new Dictionary<Mesh, Mesh>();
        static float s_ClothScale = 1f;
        static bool s_Installed;
        static bool s_ClothScaled;

        // Listas de trabajo reusadas: los barridos corren seguido y no deben generar basura.
        static readonly List<Material> s_Materials = new List<Material>(8);
        static readonly List<Renderer> s_Renderers = new List<Renderer>(32);

        readonly HashSet<int> m_World = new HashSet<int>();
        float m_NextScan, m_NextWorldScan;
        Camera m_TunedCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            // Un servidor sin pantalla no dibuja nada.
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;

            s_OutlineShader = Resources.Load<Shader>("Shaders/VersusDContorno");
            if (s_OutlineShader != null && !s_OutlineShader.isSupported) s_OutlineShader = null;
            // Celular y navegador: sin detalle (ruido por pixel) y con un antialiasing barato.
            s_Detail = !Lightweight && ClientToonPaint.ToonShader != null;
            if (s_OutlineShader == null && !s_Detail && ClientToonPaint.ToonShader == null)
            {
                Debug.LogWarning("[Toon] No estan los shaders toon: se juega sin acabado.");
                return;
            }

            if (s_OutlineShader != null)
            {
                s_Outline = new Material(s_OutlineShader) { name = "Contorno", enableInstancing = true };
                s_OutlineWorld = new Material(s_OutlineShader) { name = "ContornoEscenario", enableInstancing = true };
                s_OutlineWorld.SetFloat("_OutlineWidth", 1.6f);
                s_OutlineWorld.SetColor("_OutlineColor", new Color(0.09f, 0.07f, 0.12f, 1f));
            }

            s_Installed = true;
            var go = new GameObject(nameof(ClientToonOutline));
            DontDestroyOnLoad(go);
            go.AddComponent<ClientToonOutline>();
        }

        /// <summary>Celular o navegador: el acabado va en su version liviana.</summary>
        static bool Lightweight => Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer;

        static readonly Detail k_Cloth = new Detail(Kind.Tela, space: 0, strength: 0.12f);
        static readonly Detail k_Prop = new Detail(Kind.Grano, space: 1, strength: 0.12f);

        static Detail WorldDetail(Kind kind)
        {
            float strength = kind == Kind.Madera ? 0.2f : kind == Kind.Pasto ? 0.16f : kind == Kind.Chapa ? 0.16f : 0.14f;
            return new Detail(kind, space: 2, strength: strength);
        }

        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            m_World.Clear();
            m_NextWorldScan = Time.unscaledTime + 0.5f;
        }

        void Update()
        {
            TuneCamera();

            if (Time.unscaledTime >= m_NextScan)
            {
                m_NextScan = Time.unscaledTime + k_ScanSeconds;
                ScanCharacters();
            }

            if (Time.unscaledTime >= m_NextWorldScan)
            {
                m_NextWorldScan = Time.unscaledTime + k_WorldScanSeconds;
                ScanWorld();
            }
        }

        /// <summary>SMAA en la camara principal: el contorno con serrucho se ve barato.</summary>
        void TuneCamera()
        {
            var cam = Camera.main;
            if (cam == null || cam == m_TunedCamera) return;
            m_TunedCamera = cam;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null) return;
            if (data.antialiasing == AntialiasingMode.None)
            {
                data.antialiasing = Lightweight ? AntialiasingMode.FastApproximateAntialiasing
                    : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
            }
        }

        void ScanCharacters()
        {
            var characters = FindObjectsByType<ServerCharacter>(FindObjectsSortMode.None);
            foreach (var character in characters)
            {
                if (character == null) continue;
                Dress(character.gameObject, character.IsStealthy || character.IsExtracted);
            }
        }

        /// <summary>
        /// Pasa ya mismo un personaje (o un modelo de vista previa) por el acabado, sin esperar al
        /// barrido: lo llama <see cref="ClientBarraTint"/> en el mismo frame en que lo viste, asi
        /// el primer frame que se ve ya sale con el sombreado y el contorno de la casa.
        /// </summary>
        public static void DressNow(GameObject character, bool hide = false)
        {
            if (!s_Installed || character == null) return;
            Dress(character, hide);
        }

        static void Dress(GameObject character, bool hide)
        {
            character.GetComponentsInChildren(true, s_Renderers);
            foreach (var renderer in s_Renderers)
            {
                if (hide) Remove(renderer);
                else if (renderer is SkinnedMeshRenderer) Add(renderer, k_Cloth, s_Outline, rest: true);
                else Add(renderer, k_Prop, s_Outline, rest: false);
            }
        }

        /// <summary>El escenario y los props: lo que no es personaje ni efecto.</summary>
        void ScanWorld()
        {
            var renderers = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            foreach (var renderer in renderers)
            {
                if (renderer == null || !m_World.Add(renderer.GetInstanceID())) continue;
                if (renderer.GetComponentInParent<ServerCharacter>() != null) continue;
                if (renderer.isPartOfStaticBatch) continue;
                if (renderer.gameObject.layer == LayerMask.NameToLayer("UI")) continue;

                // Lo enorme (el piso, paredes largas) lleva detalle pero no contorno: el borde de
                // un plano no se ve y el casco de una caja gigante se nota.
                // En celular el escenario va liso y sin contorno: es la mayoria de los objetos en
                // pantalla y lo que menos se mira. Igual pasa a la luz toon.
                bool big = renderer.bounds.size.magnitude > k_MaxOutlineSize;
                Material outline = big || Lightweight ? null : s_OutlineWorld;
                Add(renderer, WorldDetail(KindOf(renderer)), outline, rest: false);
            }
        }

        /// <summary>Que superficie es, por el nombre del objeto, de sus padres o del material.</summary>
        static Kind KindOf(Renderer renderer)
        {
            var text = new System.Text.StringBuilder();
            for (var t = renderer.transform; t != null; t = t.parent) text.Append(t.name).Append(' ');
            if (renderer.sharedMaterial != null) text.Append(renderer.sharedMaterial.name);
            string s = text.ToString().ToLowerInvariant();

            if (Has(s, "pasto", "grass", "cesped", "césped", "cancha", "pitch", "turf")) return Kind.Pasto;
            if (Has(s, "madera", "wood", "pallet", "crate", "caja", "tabla", "banco", "bench", "plank", "barrel", "tonel")) return Kind.Madera;
            if (Has(s, "contenedor", "container", "chapa", "metal", "camion", "truck", "auto", "car", "valla",
                    "reja", "fence", "poste", "farol", "lamp", "galpon", "shed", "techo", "roof")) return Kind.Chapa;
            if (Has(s, "piso", "floor", "ground", "suelo", "tierra")) return Kind.Pasto;
            return Kind.Piedra;
        }

        static bool Has(string s, params string[] words)
        {
            foreach (var w in words)
            {
                if (s.Contains(w)) return true;
            }

            return false;
        }

        static void Add(Renderer renderer, Detail detail, Material outline, bool rest)
        {
            if (renderer == null) return;
            if (renderer is ParticleSystemRenderer || renderer is LineRenderer || renderer is TrailRenderer) return;
            if (!renderer.enabled || renderer.forceRenderingOff) return;

            renderer.GetSharedMaterials(s_Materials);
            if (s_Materials.Count == 0) return;
            // Ya pasado: tiene el contorno, o un material con detalle hecho aca (el escenario
            // grande no lleva contorno). Por shader y no por material: si alguien clono los
            // materiales, el contorno ya esta aunque no sea la misma instancia.
            foreach (var m in s_Materials)
            {
                if (IsOurs(m) || ClientToonPaint.HasDetail(m)) return;
            }

            // Lo transparente (redes, vidrios, sigilo, zonas) no lleva acabado.
            foreach (var m in s_Materials)
            {
                if (m == null) continue;
                if (m.renderQueue >= (int)UnityEngine.Rendering.RenderQueue.Transparent) return;
            }

            if (!Prepare(renderer, rest)) return;

            // El sombreado de la casa: el SG_Toon de los personajes y el URP Lit del escenario
            // pasan a VersusD/Toon, con el detalle adentro. El borde de luz es de los jugadores.
            bool character = outline == s_Outline;
            bool changed = false;
            for (int i = 0; i < s_Materials.Count; i++)
            {
                var toon = ClientToonPaint.Toonify(s_Materials[i], rim: character);
                if (s_Detail)
                {
                    float scale = detail.Space == 0 ? s_ClothScale : 1f;
                    toon = ClientToonPaint.WithDetail(toon, (int)detail.Kind, detail.Space, detail.Strength, scale);
                }

                changed |= toon != s_Materials[i];
                s_Materials[i] = toon;
            }

            if (outline != null)
            {
                s_Materials.Add(outline);
                changed = true;
            }

            if (changed) renderer.sharedMaterials = s_Materials.ToArray();
        }

        static void Remove(Renderer renderer)
        {
            if (renderer == null) return;
            renderer.GetSharedMaterials(s_Materials);
            int before = s_Materials.Count;
            s_Materials.RemoveAll(IsOurs);
            if (s_Materials.Count != before) renderer.sharedMaterials = s_Materials.ToArray();
        }

        static bool IsOurs(Material material) =>
            material != null && material.shader != null && material.shader == s_OutlineShader;

        /// <summary>
        /// Le pone al renderer la malla preparada (normal suavizada, posicion de reposo). False si
        /// no se puede dibujar el acabado.
        /// </summary>
        static bool Prepare(Renderer renderer, bool rest)
        {
            Mesh mesh;
            if (renderer is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
            else if (renderer.TryGetComponent(out MeshFilter filter)) mesh = filter.sharedMesh;
            else return false;

            if (mesh == null || mesh.vertexCount > k_MaxVertices) return false;
            // Sin contorno ni detalle en reposo no hace falta la malla preparada.
            if (!s_Detail && s_OutlineShader == null) return true;
            if (s_Smoothed.ContainsValue(mesh))
            {
                ScaleCloth(renderer, mesh, rest);
                return true;
            }

            if (!s_Smoothed.TryGetValue(mesh, out var prepared))
            {
                prepared = mesh.isReadable ? BuildPrepared(mesh) : null;
                s_Smoothed[mesh] = prepared;
            }

            // Sin malla legible: contorno por la normal comun (algo de rendija en las esquinas) y
            // la tela queda lisa (no hay pose de reposo).
            if (prepared == null) return true;

            if (renderer is SkinnedMeshRenderer s) s.sharedMesh = prepared;
            else renderer.GetComponent<MeshFilter>().sharedMesh = prepared;
            ScaleCloth(renderer, prepared, rest);
            return true;
        }

        /// <summary>
        /// La pose de reposo esta en unidades de la malla, no en metros: la escala de la trama sale
        /// del primer cuerpo que se prepara (todos los personajes son del mismo pack).
        /// </summary>
        static void ScaleCloth(Renderer renderer, Mesh mesh, bool rest)
        {
            if (!rest || s_ClothScaled) return;
            float local = mesh.bounds.size.magnitude;
            float world = renderer.bounds.size.magnitude;
            if (local < 1e-5f || world < 1e-3f) return;
            s_ClothScale = world / local;
            s_ClothScaled = true;
        }

        static Mesh BuildPrepared(Mesh source)
        {
            var mesh = Instantiate(source);
            mesh.name = source.name + " (toon)";
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            if (normals == null || normals.Length != vertices.Length) return null;

            var sums = new Dictionary<Vector3Int, Vector3>(vertices.Length);
            var keys = new Vector3Int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                var key = new Vector3Int(Mathf.RoundToInt(v.x * 10000f), Mathf.RoundToInt(v.y * 10000f), Mathf.RoundToInt(v.z * 10000f));
                keys[i] = key;
                sums.TryGetValue(key, out var sum);
                sums[key] = sum + normals[i];
            }

            var tangents = new Vector4[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var n = sums[keys[i]];
                n = n.sqrMagnitude > 1e-8f ? n.normalized : normals[i];
                tangents[i] = new Vector4(n.x, n.y, n.z, 1f);
            }

            mesh.tangents = tangents;
            mesh.SetUVs(3, new List<Vector3>(vertices));
            return mesh;
        }
    }
}
