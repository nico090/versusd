using System.Collections.Generic;
using TMPro;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameState;
using UnityEngine;
using UnityEngine.AI;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// La cancha y la tribuna, armadas en el cliente: la pelota, los dos arcos, las lineas de cal,
    /// los trapos de las barras colgados alrededor, banderines celeste y blancos, reflectores,
    /// papelitos y humo de bengala.
    /// </summary>
    /// <remarks>
    /// <para>Todo es decorado de cliente salvo la pelota y los arcos, cuya posicion manda el
    /// servidor (<see cref="NetworkGameState.PitchReady"/>). El resto se acomoda alrededor de la
    /// zona caminable, que el cliente conoce porque el NavMesh viene horneado en la escena.</para>
    ///
    /// <para>Primitivas, quads y particulas armadas en codigo, sin prefabs ni texturas importadas:
    /// un asset nuevo con el Editor abierto puede no llegar al build, y esto se arma igual en
    /// cualquier build, WebGL incluido. Ningun objeto tiene collider: es escenografia.</para>
    ///
    /// <para>Los textos de los trapos son inventados. Nada de nombres de clubes ni de barras
    /// reales; ver <see cref="ClubColors"/>.</para>
    /// </remarks>
    public class ClientStadiumVisuals : MonoBehaviour
    {
        static readonly Color k_Celeste = new Color(0.455f, 0.675f, 0.875f);
        static readonly Color k_Blanco = new Color(0.96f, 0.95f, 0.92f);
        static readonly Color k_Cal = new Color(0.97f, 0.97f, 0.94f, 0.75f);

        /// <summary>Lo que dicen los trapos: vive en <see cref="Relato.Trapos"/>.</summary>
        static string[] k_Slogans => Relato.Trapos;

        static ClientStadiumVisuals s_Instance;

        NetworkGameState m_GameState;
        GameObject m_Root;
        Transform m_Ball;
        Vector3 m_BallShown;
        Vector3 m_LastSyncedBall;
        float m_SinceSync;

        public static void Install()
        {
            if (s_Instance != null)
            {
                return;
            }

            var host = new GameObject(nameof(ClientStadiumVisuals));
            DontDestroyOnLoad(host);
            s_Instance = host.AddComponent<ClientStadiumVisuals>();
        }

        void Update()
        {
            if (m_GameState == null)
            {
                if (m_Root != null)
                {
                    Destroy(m_Root);
                    m_Root = null;
                }

                m_GameState = FindAnyObjectByType<NetworkGameState>();
                return;
            }

            if (m_Root == null)
            {
                if (!m_GameState.PitchReady) return;
                Build();
            }

            UpdateBall();
        }

        // ── Pelota ────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Entre un envio del servidor y el siguiente, la pelota sigue rodando con la ultima
        /// velocidad conocida; cuando llega una posicion nueva, se corrige suave hacia ella.
        /// </summary>
        void UpdateBall()
        {
            if (m_Ball == null) return;

            var synced = m_GameState.BallPosition;
            if (synced != m_LastSyncedBall)
            {
                m_LastSyncedBall = synced;
                m_SinceSync = 0f;
            }
            else
            {
                m_SinceSync += Time.deltaTime;
            }

            var velocity = FootballLogic.Flat(m_GameState.BallVelocity);
            var predicted = synced + velocity * Mathf.Min(m_SinceSync, 0.25f);
            var previous = m_BallShown;
            m_BallShown = (m_BallShown - predicted).sqrMagnitude > 9f
                ? predicted
                : Vector3.Lerp(m_BallShown, predicted, 1f - Mathf.Exp(-14f * Time.deltaTime));

            m_Ball.position = m_BallShown + Vector3.up * FootballRules.BallRadius;

            // Rueda: gira alrededor del eje perpendicular a hacia donde va.
            var moved = FootballLogic.Flat(m_BallShown - previous);
            if (moved.sqrMagnitude > 1e-6f)
            {
                var axis = Vector3.Cross(Vector3.up, moved.normalized);
                float degrees = moved.magnitude / FootballRules.BallRadius * Mathf.Rad2Deg;
                m_Ball.Rotate(axis, degrees, Space.World);
            }
        }

        // ── Armado ────────────────────────────────────────────────────────────────────────────

        void Build()
        {
            m_Root = new GameObject("Estadio");

            var centre = m_GameState.PitchCentre;
            var goalA = m_GameState.GoalA;
            var goalB = m_GameState.GoalB;
            Bounds(out var min, out var max, centre);

            BuildBall(centre);
            // Las lineas de cal son de la cancha: en el potrero y en el puerto no hay.
            if (m_GameState.IsFootball) BuildPitchLines(centre, goalA, goalB);
            BuildGoal(goalA, centre);
            BuildGoal(goalB, centre);
            // La tribuna con trapos y torres es del estadio: el potrero y el puerto tienen su
            // propio borde (paredones, galpones) y su propia luz.
            if (m_GameState.IsFootball) BuildTribune(min, max, centre);

            Debug.Log("[Estadio] Cancha y tribuna armadas.");
        }

        static void Bounds(out Vector3 min, out Vector3 max, Vector3 fallback)
        {
            if (!GameState.ArenaBuilder.TryGetPlayBounds(out min, out max))
            {
                min = fallback - new Vector3(20f, 0f, 20f);
                max = fallback + new Vector3(20f, 0f, 20f);
            }
        }

        void BuildBall(Vector3 centre)
        {
            var ball = Piece(PrimitiveType.Sphere, m_Root.transform, "Pelota", BallMaterial());
            ball.localScale = Vector3.one * FootballRules.BallRadius * 2f;
            m_Ball = ball;
            m_BallShown = centre;
            m_LastSyncedBall = centre;
        }

        void BuildPitchLines(Vector3 centre, Vector3 goalA, Vector3 goalB)
        {
            var lines = new GameObject("Lineas").transform;
            lines.SetParent(m_Root.transform, false);
            var cal = ClientZoneVisuals.BuildMaterial(k_Cal);

            var axis = FootballLogic.Flat(goalB - goalA);
            float length = axis.magnitude;
            if (length < 1f) return;
            axis /= length;
            var across = Vector3.Cross(Vector3.up, axis);
            var rotation = Quaternion.LookRotation(axis, Vector3.up);
            float lift = 0.04f;

            // Mitad de cancha, perpendicular al eje de los arcos.
            Stripe(lines, cal, centre + Vector3.up * lift, Quaternion.LookRotation(across), 0.12f, 14f);

            // Circulo central.
            var circle = Ring(lines, cal, 3f, 0.12f);
            circle.position = centre + Vector3.up * lift;

            // Areas: un rectangulo abierto delante de cada arco.
            foreach (var goal in new[] { goalA, goalB })
            {
                var inward = FootballLogic.Flat(centre - goal).normalized;
                var front = goal + inward * 4f + Vector3.up * lift;
                Stripe(lines, cal, front, Quaternion.LookRotation(across), 0.12f, 9f);
                Stripe(lines, cal, goal + inward * 2f + across * 4.5f + Vector3.up * lift, rotation, 0.12f, 4f);
                Stripe(lines, cal, goal + inward * 2f - across * 4.5f + Vector3.up * lift, rotation, 0.12f, 4f);
            }
        }

        void BuildGoal(Vector3 goal, Vector3 centre)
        {
            var inward = FootballLogic.Flat(centre - goal).normalized;
            if (inward.sqrMagnitude < 1e-4f) inward = Vector3.forward;
            var across = Vector3.Cross(Vector3.up, inward);

            var root = new GameObject("Arco").transform;
            root.SetParent(m_Root.transform, false);
            root.position = goal;
            root.rotation = Quaternion.LookRotation(inward, Vector3.up);

            var white = ClientZoneVisuals.BuildMaterial(k_Blanco);
            float half = FootballRules.GoalWidth * 0.5f;
            const float height = 2.4f;
            const float depth = FootballRules.GoalDepth;

            foreach (float side in new[] { -1f, 1f })
            {
                var post = Piece(PrimitiveType.Cylinder, root, "Palo", white);
                post.localPosition = new Vector3(side * half, height * 0.5f, 0f);
                post.localScale = new Vector3(0.14f, height * 0.5f, 0.14f);
            }

            var bar = Piece(PrimitiveType.Cylinder, root, "Travesano", white);
            bar.localPosition = new Vector3(0f, height, 0f);
            bar.localRotation = Quaternion.Euler(0f, 0f, 90f);
            bar.localScale = new Vector3(0.14f, half, 0.14f);

            // La red: una caja translucida detras del arco, como se ve una red desde lejos.
            var net = Piece(PrimitiveType.Cube, root, "Red", ClientZoneVisuals.BuildMaterial(new Color(1f, 1f, 1f, 0.18f)));
            net.localPosition = new Vector3(0f, height * 0.5f, -depth * 0.5f);
            net.localScale = new Vector3(FootballRules.GoalWidth, height, depth);
        }

        void BuildTribune(Vector3 min, Vector3 max, Vector3 centre)
        {
            var tribune = new GameObject("Tribuna").transform;
            tribune.SetParent(m_Root.transform, false);
            float floor = centre.y;

            // Las cuatro esquinas, un poco afuera de la zona caminable.
            var corners = new[]
            {
                new Vector3(min.x - 1.5f, floor, min.z - 1.5f),
                new Vector3(max.x + 1.5f, floor, min.z - 1.5f),
                new Vector3(max.x + 1.5f, floor, max.z + 1.5f),
                new Vector3(min.x - 1.5f, floor, max.z + 1.5f),
            };

            // Trapos colgados a lo largo de los cuatro lados, mirando a la cancha.
            int slogan = 0;
            for (int side = 0; side < 4; side++)
            {
                var a = corners[side];
                var b = corners[(side + 1) % 4];
                float length = Vector3.Distance(a, b);
                int count = Mathf.Clamp(Mathf.FloorToInt(length / 9f), 1, 5);
                for (int i = 0; i < count; i++)
                {
                    var at = Vector3.Lerp(a, b, (i + 0.5f) / count);
                    var barra = ClubColors.All[(side * 3 + i) % ClubColors.All.Length];
                    Trapo(tribune, at + Vector3.up * 2.6f, centre, barra, k_Slogans[slogan++ % k_Slogans.Length]);
                }

                Banderines(tribune, a + Vector3.up * 5f, b + Vector3.up * 5f);
            }

            foreach (var corner in corners)
            {
                Reflector(tribune, corner, centre);
            }

            Papelitos(tribune, min, max, floor);

            // Humo de bengala en dos esquinas opuestas: rojo de un lado, azul del otro.
            Bengala(tribune, corners[0], new Color(1f, 0.25f, 0.2f));
            Bengala(tribune, corners[2], new Color(0.35f, 0.55f, 1f));
        }

        // ── Piezas ────────────────────────────────────────────────────────────────────────────

        static void Trapo(Transform parent, Vector3 at, Vector3 lookAt, Barra barra, string text)
        {
            var root = new GameObject("Trapo").transform;
            root.SetParent(parent, false);
            root.position = at;
            var facing = FootballLogic.Flat(lookAt - at);
            root.rotation = Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? -facing : Vector3.forward);

            // Tres franjas: primario, secundario, primario. Lo mas reconocible de un trapo.
            const float width = 6f;
            const float stripe = 0.55f;
            var primary = ClientZoneVisuals.BuildMaterial(barra.Primary);
            var secondary = ClientZoneVisuals.BuildMaterial(barra.Secondary);
            for (int i = 0; i < 3; i++)
            {
                var band = Piece(PrimitiveType.Cube, root, "Franja", i == 1 ? secondary : primary);
                band.localPosition = new Vector3(0f, (1 - i) * stripe, 0f);
                band.localScale = new Vector3(width, stripe, 0.04f);
            }

            // La frase pintada en la franja del medio, del lado que mira a la cancha.
            var label = new GameObject("Frase");
            label.transform.SetParent(root, false);
            label.transform.localPosition = new Vector3(0f, 0f, 0.03f);
            label.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var tmp = label.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = 4.2f;
            tmp.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.color = ClubColors.Luma(barra.Secondary) > 0.5f ? new Color(0.06f, 0.05f, 0.05f) : k_Blanco;
            tmp.rectTransform.sizeDelta = new Vector2(width, stripe);
        }

        static void Banderines(Transform parent, Vector3 a, Vector3 b)
        {
            var celeste = ClientZoneVisuals.BuildMaterial(k_Celeste);
            var blanco = ClientZoneVisuals.BuildMaterial(k_Blanco);
            float length = Vector3.Distance(a, b);
            int count = Mathf.Clamp(Mathf.FloorToInt(length / 0.9f), 2, 60);
            var along = (b - a).normalized;
            var rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, along), Vector3.up);

            for (int i = 0; i < count; i++)
            {
                float t = (i + 0.5f) / count;
                // La cuerda cuelga un poco en el medio.
                float sag = Mathf.Sin(t * Mathf.PI) * 0.6f;
                var flag = Piece(PrimitiveType.Cube, parent, "Banderin", i % 2 == 0 ? celeste : blanco);
                flag.position = Vector3.Lerp(a, b, t) - Vector3.up * (sag + 0.25f);
                // Un rombo colgando de una punta lee como triangulo de banderin a la distancia.
                flag.rotation = rotation * Quaternion.Euler(0f, 0f, 45f);
                flag.localScale = new Vector3(0.42f, 0.42f, 0.02f);
            }
        }

        static void Reflector(Transform parent, Vector3 at, Vector3 lookAt)
        {
            var pole = Piece(PrimitiveType.Cylinder, parent, "Torre", ClientZoneVisuals.BuildMaterial(new Color(0.2f, 0.19f, 0.18f)));
            pole.position = at + Vector3.up * 5f;
            pole.localScale = new Vector3(0.3f, 5f, 0.3f);

            var head = Piece(PrimitiveType.Cube, parent, "Reflector", ClientZoneVisuals.BuildMaterial(new Color(1f, 0.95f, 0.7f)));
            head.position = at + Vector3.up * 10.2f;
            var facing = FootballLogic.Flat(lookAt - at);
            head.rotation = Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? facing : Vector3.forward) *
                            Quaternion.Euler(25f, 0f, 0f);
            head.localScale = new Vector3(1.6f, 0.9f, 0.3f);

            // La luz de verdad: un cono blanco hacia el medio de la cancha, sin sombras (cuatro
            // sombras de spot son caras, y en una cancha de noche no se extranan).
            var lamp = new GameObject("Luz");
            lamp.transform.SetParent(parent, false);
            lamp.transform.position = at + Vector3.up * 10f;
            var toCentre = lookAt - lamp.transform.position;
            lamp.transform.rotation = Quaternion.LookRotation(toCentre.sqrMagnitude > 1e-4f ? toCentre : Vector3.down);
            var light = lamp.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(1f, 0.98f, 0.92f);
            light.range = Mathf.Max(30f, toCentre.magnitude * 1.6f);
            light.spotAngle = 75f;
            light.intensity = 2.2f;
            light.shadows = LightShadows.None;
        }

        static void Papelitos(Transform parent, Vector3 min, Vector3 max, float floor)
        {
            var host = new GameObject("Papelitos");
            host.transform.SetParent(parent, false);
            host.transform.position = new Vector3((min.x + max.x) * 0.5f, floor + 9f, (min.z + max.z) * 0.5f);

            var system = host.AddComponent<ParticleSystem>();
            system.Stop();

            var main = system.main;
            main.startLifetime = 7f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.04f;
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;

            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(k_Blanco, 0f), new GradientColorKey(k_Celeste, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            main.startColor = new ParticleSystem.MinMaxGradient(gradient) { mode = ParticleSystemGradientMode.RandomColor };

            var emission = system.emission;
            emission.rateOverTime = 45f;

            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(Mathf.Max(4f, max.x - min.x), 0.5f, Mathf.Max(4f, max.z - min.z));

            // Que bailen al caer, como papel picado y no como lluvia.
            var noise = system.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.35f;

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.material = ClientZoneVisuals.BuildMaterial(Color.white);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            system.Play();
        }

        static void Bengala(Transform parent, Vector3 at, Color colour)
        {
            var host = new GameObject("Bengala");
            host.transform.SetParent(parent, false);
            host.transform.position = at + Vector3.up * 1.2f;

            var system = host.AddComponent<ParticleSystem>();
            system.Stop();

            var main = system.main;
            main.startLifetime = 6f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            main.startColor = new Color(colour.r, colour.g, colour.b, 0.35f);

            var emission = system.emission;
            emission.rateOverTime = 14f;

            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.4f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(colour, 0f), new GradientColorKey(colour * 0.6f, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.4f, 0.15f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            var grow = system.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 1.6f));

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.material = SmokeMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            system.Play();
        }

        // ── Utilidades ────────────────────────────────────────────────────────────────────────

        static Transform Piece(PrimitiveType type, Transform parent, string name, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (material != null) renderer.sharedMaterial = material;

            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static void Stripe(Transform parent, Material material, Vector3 at, Quaternion rotation, float width, float length)
        {
            var stripe = Piece(PrimitiveType.Cube, parent, "Cal", material);
            stripe.position = at;
            stripe.rotation = rotation;
            stripe.localScale = new Vector3(width, 0.01f, length);
        }

        static Transform Ring(Transform parent, Material material, float radius, float width)
        {
            const int segments = 48;
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i * 2] = d * (radius - width);
                vertices[i * 2 + 1] = d * radius;
                int next = (i + 1) % segments;
                // Orden para que la cara mire hacia arriba.
                triangles[i * 6] = i * 2;
                triangles[i * 6 + 1] = next * 2 + 1;
                triangles[i * 6 + 2] = i * 2 + 1;
                triangles[i * 6 + 3] = i * 2;
                triangles[i * 6 + 4] = next * 2;
                triangles[i * 6 + 5] = next * 2 + 1;
            }

            var mesh = new Mesh { name = "CirculoCentral" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();

            var go = new GameObject("CirculoCentral");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Material s_BallMaterial;

        /// <summary>El material de la pelota, compartido con los proyectiles.</summary>
        internal static Material BallMaterial()
        {
            if (s_BallMaterial == null) s_BallMaterial = Textured(BallTexture());
            return s_BallMaterial;
        }

        /// <summary>Material opaco y sin luz con una textura, para la pelota.</summary>
        static Material Textured(Texture2D texture)
        {
            var shader = ClientZoneVisuals.ResolveShader();
            var material = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
            foreach (var property in new[] { "_BaseMap", "_MainTex" })
            {
                if (material.HasProperty(property)) material.SetTexture(property, texture);
            }

            foreach (var property in new[] { "_BaseColor", "_Color" })
            {
                if (material.HasProperty(property)) material.SetColor(property, Color.white);
            }

            return material;
        }

        /// <summary>
        /// La pelota clasica: blanca con manchas negras. Una textura equirectangular con circulos
        /// en latitudes alternadas alcanza para que se lea y para que se note que rueda.
        /// </summary>
        static Texture2D BallTexture()
        {
            const int w = 128, h = 64;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Pelota",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat,
            };

            var spots = new List<Vector2>();
            for (int i = 0; i < 6; i++) spots.Add(new Vector2(i / 6f, 0.72f));
            for (int i = 0; i < 6; i++) spots.Add(new Vector2((i + 0.5f) / 6f, 0.28f));
            spots.Add(new Vector2(0f, 1f));
            spots.Add(new Vector2(0f, 0f));

            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w;
                    float v = y / (float)h;
                    bool black = false;
                    foreach (var s in spots)
                    {
                        float du = Mathf.Abs(u - s.x);
                        du = Mathf.Min(du, 1f - du) * Mathf.Sin(Mathf.PI * v) * 2f;
                        float dv = v - s.y;
                        if (du * du + dv * dv < 0.0085f) { black = true; break; }
                    }

                    pixels[y * w + x] = black ? new Color32(18, 16, 15, 255) : new Color32(247, 245, 238, 255);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        static Material s_Smoke;

        /// <summary>Un circulo blando, para que el humo sean nubes y no cuadrados.</summary>
        static Material SmokeMaterial()
        {
            if (s_Smoke != null) return s_Smoke;

            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Humo",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
            };

            var pixels = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = new Vector2(x + 0.5f - half, y + 0.5f - half).magnitude / half;
                    float a = Mathf.Clamp01(1f - d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();

            s_Smoke = ClientZoneVisuals.BuildMaterial(Color.white);
            if (s_Smoke != null)
            {
                foreach (var property in new[] { "_BaseMap", "_MainTex" })
                {
                    if (s_Smoke.HasProperty(property)) s_Smoke.SetTexture(property, texture);
                }
            }

            return s_Smoke;
        }

        void OnDestroy()
        {
            if (m_Root != null) Destroy(m_Root);
            if (s_Instance == this) s_Instance = null;
        }
    }
}
