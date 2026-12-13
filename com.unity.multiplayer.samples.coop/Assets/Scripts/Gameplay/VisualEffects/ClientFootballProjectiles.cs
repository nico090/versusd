using UnityEngine;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Cambia el grafico de cada proyectil por lo que se tira en una pelea de barras: las flechas
    /// del arquero son piedras, y el rayo y el meteoro del mago son molotovs. El proyectil sigue
    /// siendo el mismo objeto, con la misma fisica y el mismo daño: solo cambia lo que se ve.
    /// </summary>
    /// <remarks>
    /// <para>Se llama desde donde nace cada proyectil (<c>PhysicsProjectile.OnStartClient</c>,
    /// <c>FXProjectile.Initialize</c> y el cuerpo que cae del meteoro). Esconde los renderers y
    /// las particulas que traia; las explosiones de impacto quedan, son genericas.</para>
    ///
    /// <para>Los modelos (<see cref="BuildRock"/>, <see cref="BuildMolotov"/>) son los mismos que
    /// lleva en la mano cada personaje (<see cref="ClientFootballProps"/>): lo que tenes en la mano
    /// es lo que tiras.</para>
    /// </remarks>
    public static class ClientFootballProjectiles
    {
        const string k_ModelName = "Arrojadizo";

        /// <summary>Que vuela.</summary>
        public enum Thrown
        {
            Piedra,
            Molotov,
        }

        static Material s_Rock;
        static Material s_RockDark;
        static Material s_Glass;
        static Material s_Rag;
        static Material s_Flame;

        /// <summary>Esconde el grafico de <paramref name="projectile"/> y le pone lo que vuela.</summary>
        /// <param name="size">Tamaño en metros, en el mundo.</param>
        /// <param name="withModel">False para esconder sin poner nada (piezas extra del mismo grafico).</param>
        public static void Arm(GameObject projectile, Thrown kind, float size, bool withModel = true)
        {
            if (projectile == null || Application.isBatchMode) return;
            if (projectile.transform.Find(k_ModelName) != null) return;

            foreach (var renderer in projectile.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = false;
            }

            if (!withModel) return;

            var root = new GameObject(k_ModelName).transform;
            root.SetParent(projectile.transform, false);
            float lossy = Mathf.Max(0.0001f, Mathf.Abs(projectile.transform.lossyScale.x));
            float unit = size / lossy;

            if (kind == Thrown.Piedra)
            {
                BuildRock(root, unit);
                root.gameObject.AddComponent<Spin>().DegreesPerSecond = 540f;
            }
            else
            {
                BuildMolotov(root, unit, lit: true);
                Fire(root, size);
                // Da vueltas de punta, como una botella revoleada.
                root.gameObject.AddComponent<Spin>().DegreesPerSecond = 720f;
            }
        }

        /// <summary>
        /// Un cascote de <paramref name="size"/> unidades: dos bultos chatos y torcidos, para que
        /// se lea como piedra y no como pelota.
        /// </summary>
        public static void BuildRock(Transform parent, float size)
        {
            var main = Piece(PrimitiveType.Sphere, parent, RockMaterial(false));
            main.localScale = new Vector3(1f, 0.72f, 0.85f) * size;
            main.localRotation = Quaternion.Euler(12f, 35f, -8f);

            var lump = Piece(PrimitiveType.Sphere, parent, RockMaterial(true));
            lump.localPosition = new Vector3(0.22f, 0.12f, -0.1f) * size;
            lump.localScale = new Vector3(0.62f, 0.5f, 0.58f) * size;
            lump.localRotation = Quaternion.Euler(-20f, 10f, 25f);
        }

        /// <summary>
        /// Una molotov de <paramref name="height"/> unidades de alto, parada sobre su eje Y: botella
        /// verde, cuello, el trapo metido en el pico y, si <paramref name="lit"/>, la llama.
        /// </summary>
        public static void BuildMolotov(Transform parent, float height, bool lit)
        {
            float h = height;
            var body = Piece(PrimitiveType.Cylinder, parent, GlassMaterial());
            body.localPosition = new Vector3(0f, -0.12f * h, 0f);
            body.localScale = new Vector3(0.36f * h, 0.3f * h, 0.36f * h);

            var shoulder = Piece(PrimitiveType.Sphere, parent, GlassMaterial());
            shoulder.localPosition = new Vector3(0f, 0.17f * h, 0f);
            shoulder.localScale = new Vector3(0.36f * h, 0.22f * h, 0.36f * h);

            var neck = Piece(PrimitiveType.Cylinder, parent, GlassMaterial());
            neck.localPosition = new Vector3(0f, 0.32f * h, 0f);
            neck.localScale = new Vector3(0.13f * h, 0.12f * h, 0.13f * h);

            var rag = Piece(PrimitiveType.Cube, parent, RagMaterial());
            rag.localPosition = new Vector3(0.02f * h, 0.47f * h, 0f);
            rag.localRotation = Quaternion.Euler(0f, 0f, 18f);
            rag.localScale = new Vector3(0.1f * h, 0.2f * h, 0.08f * h);

            if (lit)
            {
                var flame = Piece(PrimitiveType.Sphere, parent, FlameMaterial());
                flame.localPosition = new Vector3(0.03f * h, 0.6f * h, 0f);
                flame.localScale = new Vector3(0.16f * h, 0.24f * h, 0.16f * h);
                flame.gameObject.AddComponent<Flicker>();
            }
        }

        /// <summary>Estela de fuego y humo, en el mundo: queda atras mientras la botella avanza.</summary>
        static void Fire(Transform at, float size)
        {
            var host = new GameObject("Fuego");
            host.transform.SetParent(at, false);
            var system = host.AddComponent<ParticleSystem>();
            system.Stop();

            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = 0.3f;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.35f, size * 0.7f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.2f, 0.9f), new Color(1f, 0.35f, 0.1f, 0.8f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.maxParticles = 80;

            var emission = system.emission;
            emission.rateOverTime = 60f;

            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;

            var colourOverLife = system.colorOverLifetime;
            colourOverLife.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.8f, 0.3f), 0f), new GradientColorKey(new Color(0.25f, 0.22f, 0.2f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            colourOverLife.color = new ParticleSystem.MinMaxGradient(gradient);

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.material = ClientZoneVisuals.BuildMoteMaterial();
            system.Play();
        }

        static Transform Piece(PrimitiveType type, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        // Materiales compartidos: un proyectil nace muchas veces por partida, y uno nuevo por
        // cada tiro llenaria la memoria de materiales que nadie destruye.
        static Material RockMaterial(bool dark) => dark
            ? s_RockDark != null ? s_RockDark : s_RockDark = ClientToonPaint.Paint(new Color(0.36f, 0.34f, 0.31f), name: "Piedra")
            : s_Rock != null ? s_Rock : s_Rock = ClientToonPaint.Paint(new Color(0.52f, 0.50f, 0.46f), name: "Piedra");

        static Material GlassMaterial() =>
            s_Glass != null ? s_Glass : s_Glass = ClientToonPaint.Paint(new Color(0.18f, 0.48f, 0.24f), name: "Vidrio");

        static Material RagMaterial() =>
            s_Rag != null ? s_Rag : s_Rag = ClientToonPaint.Paint(new Color(0.86f, 0.80f, 0.66f), name: "Tela");

        static Material FlameMaterial() =>
            s_Flame != null ? s_Flame : s_Flame = ClientZoneVisuals.BuildMaterial(new Color(1f, 0.62f, 0.15f));

        /// <summary>Gira sobre si mismo mientras vuela.</summary>
        class Spin : MonoBehaviour
        {
            public float DegreesPerSecond = 600f;
            readonly Vector3 m_Axis = new Vector3(1f, 0.15f, 0.1f).normalized;

            void Update() => transform.Rotate(m_Axis, DegreesPerSecond * Time.deltaTime, Space.Self);
        }

        /// <summary>La llama del trapo: late, para que se lea como fuego y no como una bola naranja.</summary>
        class Flicker : MonoBehaviour
        {
            Vector3 m_Base;
            float m_Seed;

            void Start()
            {
                m_Base = transform.localScale;
                m_Seed = Random.value * 10f;
            }

            void Update()
            {
                float t = Time.time * 11f + m_Seed;
                transform.localScale = new Vector3(
                    m_Base.x * (0.85f + Mathf.PerlinNoise(t, 0f) * 0.3f),
                    m_Base.y * (0.8f + Mathf.PerlinNoise(0f, t) * 0.45f),
                    m_Base.z * (0.85f + Mathf.PerlinNoise(t, t) * 0.3f));
            }
        }
    }
}
