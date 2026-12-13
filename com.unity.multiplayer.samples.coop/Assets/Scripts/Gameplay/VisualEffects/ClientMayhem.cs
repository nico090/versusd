using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Cliente: explosiones, chispas, humo, fogonazos y sacudida de camara. Todo procedural, sin
    /// prefabs ni assets: cada capa es un solo <see cref="ParticleSystem"/> en espacio de mundo al
    /// que se le emiten particulas sueltas, asi cien explosiones cuestan lo mismo que una.
    /// </summary>
    /// <remarks>
    /// Lo disparan el servidor (por <c>NetworkGameState.RpcBoom</c>, donde pega un poder) y los
    /// golpes que ve cada cliente (<c>ClientCharacter</c>, cuando baja la vida). La sacudida se
    /// aplica justo antes de dibujar la camara y se saca justo despues: no se mezcla con el
    /// seguimiento de la camara, que la recalcula cada cuadro.
    /// </remarks>
    public class ClientMayhem : MonoBehaviour
    {
        public enum Kind : byte
        {
            /// <summary>Fuego: area, meteoro, molotov, rayo.</summary>
            Fire,
            /// <summary>Escarcha: la nova.</summary>
            Frost,
            /// <summary>Un impacto chico: bala o proyectil que pega.</summary>
            Impact,
            /// <summary>Un corte en el aire: el giro.</summary>
            Slash,
        }

        static ClientMayhem s_Instance;

        ParticleSystem m_Fire, m_Smoke, m_Sparks, m_Ring, m_Bits;
        readonly List<(Light light, float born, float life, float peak)> m_Flashes = new List<(Light, float, float, float)>();
        readonly Queue<Light> m_FreeLights = new Queue<Light>();

        float m_Trauma;
        Camera m_ShakenCamera;
        Vector3 m_ShakeOffset;

        const int k_MaxLights = 6;

        /// <summary>
        /// Celular y navegador: la mitad de las particulas y dos fogonazos de luz a la vez. Cada luz
        /// puntual extra se paga en cada pixel de todo lo que toca.
        /// </summary>
        static readonly bool s_Lightweight = Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer;

        static int MaxLights => s_Lightweight ? 2 : k_MaxLights;

        static ClientMayhem Instance
        {
            get
            {
                if (s_Instance != null) return s_Instance;
                var go = new GameObject("Caos");
                DontDestroyOnLoad(go);
                s_Instance = go.AddComponent<ClientMayhem>();
                s_Instance.Build();
                return s_Instance;
            }
        }

        // ── API ──────────────────────────────────────────────────────────────────────────────

        /// <summary>Una explosion de radio <paramref name="radius"/> en <paramref name="at"/>.</summary>
        public static void Boom(Vector3 at, float radius, Kind kind)
        {
            if (!Application.isPlaying) return;
            Instance.Explode(at, Mathf.Clamp(radius, 0.25f, 8f), kind);
        }

        /// <summary>Un golpe a un personaje: chispas y un poco de sacudida si es el de uno.</summary>
        public static void Hurt(Vector3 at, int damage, bool mine)
        {
            if (!Application.isPlaying || damage <= 0) return;
            var self = Instance;
            float s = Mathf.Clamp(damage / 20f, 0.4f, 1.6f);
            var color = new Color(1f, 0.85f, 0.55f);
            self.Burst(self.m_Sparks, at, Mathf.RoundToInt(10 * s), 3f, 9f * s, 0.04f, 0.09f, 0.2f, 0.45f, color, 0.6f);
            self.Burst(self.m_Bits, at, Mathf.RoundToInt(6 * s), 1.5f, 4f, 0.06f, 0.14f, 0.4f, 0.7f, new Color(0.75f, 0.08f, 0.1f), 0.7f);
            self.Flash(at, 2.5f + s, 0.08f, new Color(1f, 0.6f, 0.4f));
            if (mine) Shake(0.25f + 0.2f * s);
        }

        /// <summary>Sacude la camara; se suma a lo que ya estuviera temblando.</summary>
        public static void Shake(float amount)
        {
            if (!Application.isPlaying) return;
            var self = Instance;
            self.m_Trauma = Mathf.Min(1f, self.m_Trauma + amount);
        }

        // ── Efecto ───────────────────────────────────────────────────────────────────────────

        void Explode(Vector3 at, float radius, Kind kind)
        {
            bool small = kind == Kind.Impact;
            float s = small ? 0.5f : Mathf.Lerp(0.8f, 2.2f, Mathf.InverseLerp(1f, 6f, radius));

            Color hot, warm;
            switch (kind)
            {
                case Kind.Frost: hot = new Color(0.85f, 0.97f, 1f); warm = new Color(0.3f, 0.7f, 1f); break;
                case Kind.Slash: hot = new Color(1f, 1f, 0.92f); warm = new Color(0.95f, 0.85f, 0.5f); break;
                default: hot = new Color(1f, 0.92f, 0.55f); warm = new Color(1f, 0.42f, 0.08f); break;
            }

            var up = Vector3.up * 0.3f;
            if (kind != Kind.Slash)
            {
                Burst(m_Fire, at + up, Mathf.RoundToInt(small ? 8 : 26 * s), 0.6f, (small ? 2.5f : 5f) * s,
                    0.35f * s, 1.1f * s, 0.25f, 0.55f, hot, 0f, warm);
            }

            if (kind == Kind.Fire)
            {
                Burst(m_Smoke, at + up, Mathf.RoundToInt(small ? 3 : 12 * s), 0.4f, 1.8f * s,
                    0.6f * s, 1.5f * s, 0.9f, 1.8f, new Color(0.16f, 0.15f, 0.15f, 0.75f), -0.06f);
            }

            Burst(m_Sparks, at + up, Mathf.RoundToInt(small ? 10 : 34 * s), 4f, (small ? 9f : 15f) * Mathf.Sqrt(s),
                0.04f, 0.1f, 0.25f, 0.7f, hot, 1.1f);

            if (!small)
            {
                Burst(m_Bits, at + up, Mathf.RoundToInt(14 * s), 3f, 8f * Mathf.Sqrt(s),
                    0.08f, 0.2f, 0.6f, 1.1f, new Color(0.12f, 0.1f, 0.09f), 2f);
                Ring(at, radius, warm);
            }

            Flash(at + Vector3.up, small ? 3f : radius * 2.5f + 3f, small ? 0.07f : 0.18f, warm);

            // Sacudida segun que tan cerca de la camara.
            var cam = Camera.main;
            if (cam != null)
            {
                float distance = Vector3.Distance(cam.transform.position, at);
                float near = Mathf.Clamp01(1f - distance / (small ? 10f : 28f));
                Shake(near * (small ? 0.12f : 0.25f + 0.12f * radius));
            }
        }

        void Burst(ParticleSystem system, Vector3 at, int count, float upBias, float speed,
            float minSize, float maxSize, float minLife, float maxLife, Color color, float gravity, Color? second = null)
        {
            if (system == null || count <= 0) return;
            if (s_Lightweight) count = (count + 1) / 2;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                var dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * upBias + dir.y * 0.2f;
                p.position = at + dir.normalized * Random.Range(0f, 0.25f);
                p.velocity = dir.normalized * (speed * Random.Range(0.35f, 1f)) + Vector3.down * gravity;
                p.startSize = Random.Range(minSize, maxSize);
                p.startLifetime = Random.Range(minLife, maxLife);
                p.rotation = Random.Range(0f, 360f);
                p.startColor = second.HasValue ? Color.Lerp(color, second.Value, Random.value) : color;
                system.Emit(p, 1);
            }
        }

        void Ring(Vector3 at, float radius, Color color)
        {
            if (m_Ring == null) return;
            var p = new ParticleSystem.EmitParams
            {
                applyShapeToPosition = false,
                position = at + Vector3.up * 0.08f,
                velocity = Vector3.zero,
                startSize = radius * 2.4f,
                startLifetime = 0.35f,
                startColor = color,
            };
            m_Ring.Emit(p, 1);
        }

        void Flash(Vector3 at, float range, float life, Color color)
        {
            Light light;
            if (m_FreeLights.Count > 0) light = m_FreeLights.Dequeue();
            else if (m_Flashes.Count < MaxLights)
            {
                var go = new GameObject("Fogonazo");
                go.transform.SetParent(transform, false);
                light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
            }
            else return;

            light.transform.position = at;
            light.color = color;
            light.range = range;
            light.intensity = 0f;
            light.enabled = true;
            m_Flashes.Add((light, Time.time, life, 6f));
        }

        void Update()
        {
            for (int i = m_Flashes.Count - 1; i >= 0; i--)
            {
                var f = m_Flashes[i];
                float t = (Time.time - f.born) / f.life;
                if (t >= 1f || f.light == null)
                {
                    if (f.light != null)
                    {
                        f.light.enabled = false;
                        m_FreeLights.Enqueue(f.light);
                    }

                    m_Flashes.RemoveAt(i);
                    continue;
                }

                f.light.intensity = f.peak * (1f - t) * (1f - t);
            }

            m_Trauma = Mathf.Max(0f, m_Trauma - Time.deltaTime * 1.6f);
        }

        // ── Sacudida ─────────────────────────────────────────────────────────────────────────

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
        }

        void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (m_Trauma <= 0.001f || camera != Camera.main) return;
            float shake = m_Trauma * m_Trauma;
            float t = Time.time * 32f;
            m_ShakeOffset = new Vector3(
                (Mathf.PerlinNoise(t, 0.1f) - 0.5f) * 2f,
                (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f,
                0f) * (0.35f * shake);
            m_ShakenCamera = camera;
            camera.transform.position += camera.transform.rotation * m_ShakeOffset;
        }

        void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != m_ShakenCamera) return;
            camera.transform.position -= camera.transform.rotation * m_ShakeOffset;
            m_ShakenCamera = null;
            m_ShakeOffset = Vector3.zero;
        }

        // ── Armado ───────────────────────────────────────────────────────────────────────────

        void Build()
        {
            var soft = SoftDot(64);
            var ring = RingTexture(128);

            m_Fire = Layer("Fuego", soft, additive: true, grow: 1.7f, fadeIn: false);
            m_Smoke = Layer("Humo", soft, additive: false, grow: 2.4f, fadeIn: true, noise: 0.8f, maxParticles: 600);
            m_Sparks = Layer("Chispas", soft, additive: true, grow: 0.4f, fadeIn: false, stretch: true, gravity: 1.4f);
            m_Bits = Layer("Pedazos", soft, additive: false, grow: 0.8f, fadeIn: false, gravity: 2.2f);
            m_Ring = Layer("Onda", ring, additive: true, grow: 1f, fadeIn: false, horizontal: true, growFrom: 0.25f);
        }

        ParticleSystem Layer(string name, Texture2D texture, bool additive, float grow, bool fadeIn,
            float noise = 0f, bool stretch = false, float gravity = 0f, bool horizontal = false, float growFrom = 1f,
            int maxParticles = 1500)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;

            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, growFrom, 1f, grow));

            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                fadeIn
                    ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) }
                    : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(gradient);

            var limit = system.limitVelocityOverLifetime;
            limit.enabled = !stretch;
            limit.drag = 2.5f;
            limit.dampen = 0.08f;
            limit.limit = 40f;

            if (noise > 0f)
            {
                var n = system.noise;
                n.enabled = true;
                n.strength = noise;
                n.frequency = 0.6f;
            }

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = stretch ? ParticleSystemRenderMode.Stretch
                : horizontal ? ParticleSystemRenderMode.HorizontalBillboard
                : ParticleSystemRenderMode.Billboard;
            if (stretch)
            {
                renderer.velocityScale = 0.05f;
                renderer.lengthScale = 1.5f;
            }

            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.material = ParticleMaterial(texture, additive);
            return system;
        }

        static Material ParticleMaterial(Texture2D texture, bool additive)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader) { name = additive ? "CaosAditivo" : "CaosAlfa" };

            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", additive ? 2f : 0f);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            material.SetInt("_SrcBlend", (int)(additive ? BlendMode.SrcAlpha : BlendMode.SrcAlpha));
            material.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        static Texture2D SoftDot(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "CaosPunto" };
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static Texture2D RingTexture(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "CaosOnda" };
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) / 0.12f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
