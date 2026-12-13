using TMPro;
using UnityEngine;
using VersusD.Gameplay.GameplayObjects;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// El objeto que se para en el medio de cada zona y el cartel que flota arriba diciendo que
    /// hace: la parrilla del chori, el paravalanchas, las bengalas, la granada de gas y la puerta
    /// de salida.
    /// </summary>
    /// <remarks>
    /// <para>El disco y las chispas dicen <i>donde</i> esta la zona; el color solo no dice
    /// <i>que</i> es, y hasta ahora eso se aprendia pisandola. El modelo lo cuenta con la
    /// tematica (una parrilla cura, una granada de gas lastima) y el cartel lo dice con todas las
    /// letras, antes de entrar.</para>
    ///
    /// <para>Primitivas y materiales en codigo, como el resto del mapa (<see cref="ClientArenaVisuals"/>):
    /// nada de assets nuevos ni prefabs que el Editor pueda pisar. Sin colliders: el modelo es un
    /// adorno, la zona se sigue pudiendo caminar entera. Chico y en el centro, para no tapar la
    /// pelea que pasa adentro.</para>
    /// </remarks>
    public static class ClientZoneProps
    {
        /// <summary>Altura del icono que flota sobre el modelo.</summary>
        const float k_IconHeight = 2.4f;

        /// <summary>Altura del cartel con el nombre y el efecto.</summary>
        const float k_LabelHeight = 3.5f;

        /// <summary>Arma el modelo de una zona bajo <paramref name="parent"/>, en escala de mundo.</summary>
        public static ZoneProp Build(Transform parent, ZoneKind kind)
        {
            var root = new GameObject("Modelo").transform;
            root.SetParent(parent, false);

            var prop = root.gameObject.AddComponent<ZoneProp>();
            Color colour = ZoneRules.ColorFor(kind);

            switch (kind)
            {
                case ZoneKind.Heal: Grill(root, prop, colour); break;
                case ZoneKind.Speed: CrowdBarrier(root, prop, colour); break;
                case ZoneKind.Damage: Flares(root, prop, colour); break;
                case ZoneKind.Hazard: GasCanister(root, prop, colour); break;
                case ZoneKind.Extraction: ExitDoor(root, prop, colour); break;
            }

            prop.Label = Label(root, kind, colour);
            return prop;
        }

        // ── Puesto de chori: cura ────────────────────────────────────────────────────────────

        static void Grill(Transform root, ZoneProp prop, Color colour)
        {
            var iron = ClientArenaVisuals.Lit("zona_hierro", new Color(0.12f, 0.12f, 0.13f));
            foreach (var x in new[] { -0.6f, 0.6f })
            foreach (var z in new[] { -0.3f, 0.3f })
            {
                var leg = ClientArenaVisuals.Piece(PrimitiveType.Cylinder, root, iron);
                leg.localPosition = new Vector3(x, 0.4f, z);
                leg.localScale = new Vector3(0.07f, 0.4f, 0.07f);
            }

            var pan = ClientArenaVisuals.Piece(PrimitiveType.Cube, root, iron);
            pan.localPosition = new Vector3(0f, 0.85f, 0f);
            pan.localScale = new Vector3(1.4f, 0.16f, 0.8f);

            var embers = ClientArenaVisuals.Piece(PrimitiveType.Cube, root,
                ClientArenaVisuals.Unlit("zona_brasas", new Color(1f, 0.42f, 0.10f)));
            embers.localPosition = new Vector3(0f, 0.94f, 0f);
            embers.localScale = new Vector3(1.3f, 0.02f, 0.7f);

            var sausage = ClientArenaVisuals.Lit("zona_chorizo", new Color(0.55f, 0.16f, 0.10f));
            for (int i = 0; i < 3; i++)
            {
                var chori = ClientArenaVisuals.Piece(PrimitiveType.Capsule, root, sausage);
                chori.localPosition = new Vector3(-0.35f + i * 0.35f, 1.02f, 0f);
                chori.localRotation = Quaternion.Euler(90f, 0f, 0f);
                chori.localScale = new Vector3(0.14f, 0.3f, 0.14f);
            }

            Smoke(root, new Vector3(0f, 1.1f, 0f), new Color(0.75f, 0.75f, 0.72f, 0.5f), 10f, 0.5f, 0.3f);
            prop.Flicker = PointLight(root, new Vector3(0f, 1.4f, 0f), new Color(1f, 0.55f, 0.2f), 4f, 1.4f);

            // El icono: la cruz de "mas vida".
            var icon = Icon(root, prop);
            var green = ClientArenaVisuals.Unlit("zona_icono_cura", colour);
            Bar(icon, green, new Vector3(0.7f, 0.22f, 0.22f));
            Bar(icon, green, new Vector3(0.22f, 0.7f, 0.22f));
        }

        // ── Avalancha: velocidad ─────────────────────────────────────────────────────────────

        static void CrowdBarrier(Transform root, ZoneProp prop, Color colour)
        {
            // El paravalanchas de la tribuna: dos postes y el caño donde se cuelga la gente.
            var paint = ClientArenaVisuals.Lit("zona_paravalanchas", Color.Lerp(colour, Color.white, 0.25f));
            foreach (var x in new[] { -0.9f, 0.9f })
            {
                var post = ClientArenaVisuals.Piece(PrimitiveType.Cylinder, root, paint);
                post.localPosition = new Vector3(x, 0.55f, 0f);
                post.localScale = new Vector3(0.1f, 0.55f, 0.1f);
            }

            var rail = ClientArenaVisuals.Piece(PrimitiveType.Cylinder, root, paint);
            rail.localPosition = new Vector3(0f, 1.1f, 0f);
            rail.localRotation = Quaternion.Euler(0f, 0f, 90f);
            rail.localScale = new Vector3(0.12f, 1f, 0.12f);

            // Un trapo colgado del caño, para que se lea como tribuna y no como una baranda.
            var flag = ClientArenaVisuals.Piece(PrimitiveType.Cube, root,
                ClientArenaVisuals.Lit("zona_trapo", new Color(0.95f, 0.95f, 0.92f)));
            flag.localPosition = new Vector3(0f, 0.78f, 0.04f);
            flag.localScale = new Vector3(1.5f, 0.6f, 0.03f);

            // El icono: doble flecha que apunta para adelante y gira, como un cartel de "rapido".
            var icon = Icon(root, prop);
            var blue = ClientArenaVisuals.Unlit("zona_icono_veloz", colour);
            foreach (var offset in new[] { -0.22f, 0.22f })
            {
                Chevron(icon, blue, offset);
            }
        }

        // ── Bengalas: daño doble ─────────────────────────────────────────────────────────────

        static void Flares(Transform root, ZoneProp prop, Color colour)
        {
            // Balde de arena con tres bengalas clavadas.
            var bucket = ClientArenaVisuals.Piece(PrimitiveType.Cylinder, root,
                ClientArenaVisuals.Lit("zona_balde", new Color(0.30f, 0.30f, 0.33f)));
            bucket.localPosition = new Vector3(0f, 0.25f, 0f);
            bucket.localScale = new Vector3(0.6f, 0.25f, 0.6f);

            var stick = ClientArenaVisuals.Lit("zona_bengala", new Color(0.85f, 0.15f, 0.12f));
            var flame = ClientArenaVisuals.Unlit("zona_llama", Color.Lerp(colour, Color.white, 0.35f));
            for (int i = 0; i < 3; i++)
            {
                float angle = i * 120f;
                var tilt = Quaternion.Euler(0f, angle, 14f);
                var body = ClientArenaVisuals.Piece(PrimitiveType.Cylinder, root, stick);
                body.localPosition = new Vector3(0f, 0.75f, 0f) + tilt * new Vector3(0.1f, 0f, 0f);
                body.localRotation = tilt;
                body.localScale = new Vector3(0.08f, 0.4f, 0.08f);

                var tip = ClientArenaVisuals.Piece(PrimitiveType.Sphere, root, flame);
                tip.localPosition = body.localPosition + tilt * new Vector3(0f, 0.42f, 0f);
                tip.localScale = Vector3.one * 0.2f;
                prop.AddPulse(tip);
            }

            Smoke(root, new Vector3(0f, 1.2f, 0f), new Color(colour.r, colour.g, colour.b, 0.55f), 14f, 0.6f, 0.45f);
            prop.Flicker = PointLight(root, new Vector3(0f, 1.3f, 0f), colour, 6f, 2.2f);

            // El icono: "x2", que es exactamente lo que hace.
            var icon = Icon(root, prop);
            var text = icon.gameObject.AddComponent<TextMeshPro>();
            text.text = "x2";
            text.fontSize = 9f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = colour;
            text.rectTransform.sizeDelta = new Vector2(2f, 1.2f);
            prop.IconFacesCamera = true;
        }

        // ── Gas lacrimogeno: lastima ─────────────────────────────────────────────────────────

        static void GasCanister(Transform root, ZoneProp prop, Color colour)
        {
            // La granada tirada en el piso, largando humo.
            var canister = ClientArenaVisuals.Piece(PrimitiveType.Cylinder, root,
                ClientArenaVisuals.Lit("zona_granada", new Color(0.30f, 0.34f, 0.22f)));
            canister.localPosition = new Vector3(0f, 0.15f, 0f);
            canister.localRotation = Quaternion.Euler(0f, 30f, 90f);
            canister.localScale = new Vector3(0.3f, 0.3f, 0.3f);

            var band = ClientArenaVisuals.Piece(PrimitiveType.Cylinder, root,
                ClientArenaVisuals.Lit("zona_banda", new Color(0.9f, 0.75f, 0.1f)));
            band.localPosition = canister.localPosition;
            band.localRotation = canister.localRotation;
            band.localScale = new Vector3(0.31f, 0.06f, 0.31f);

            // Humo ancho y bajo: el gas se queda pegado al piso, en toda la zona.
            Smoke(root, new Vector3(0f, 0.3f, 0f), new Color(0.85f, 0.88f, 0.82f, 0.45f), 22f, 1.1f, 2.2f);

            // Cartel amarillo de peligro clavado al lado.
            var pole = ClientArenaVisuals.Piece(PrimitiveType.Cylinder, root,
                ClientArenaVisuals.Lit("zona_poste", new Color(0.35f, 0.35f, 0.38f)));
            pole.localPosition = new Vector3(0.9f, 0.6f, 0f);
            pole.localScale = new Vector3(0.06f, 0.6f, 0.06f);
            var sign = ClientArenaVisuals.Piece(PrimitiveType.Cube, root,
                ClientArenaVisuals.Lit("zona_cartel_peligro", new Color(0.98f, 0.82f, 0.10f)));
            sign.localPosition = new Vector3(0.9f, 1.3f, 0f);
            sign.localRotation = Quaternion.Euler(0f, 0f, 45f);
            sign.localScale = new Vector3(0.55f, 0.55f, 0.04f);
            SignText(root, "!", new Vector3(0.9f, 1.3f, 0f), 0.025f, 6f, Color.black);

            // El icono: un "!" rojo grande, el signo de peligro que todos leen sin pensar.
            var icon = Icon(root, prop);
            var text = icon.gameObject.AddComponent<TextMeshPro>();
            text.text = "!";
            text.fontSize = 11f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = colour;
            text.rectTransform.sizeDelta = new Vector2(1.2f, 1.4f);
            prop.IconFacesCamera = true;
        }

        // ── Salida de extraccion ─────────────────────────────────────────────────────────────

        static void ExitDoor(Transform root, ZoneProp prop, Color colour)
        {
            var frame = ClientArenaVisuals.Lit("zona_marco", new Color(0.55f, 0.57f, 0.60f));
            foreach (var x in new[] { -1.1f, 1.1f })
            {
                var post = ClientArenaVisuals.Piece(PrimitiveType.Cube, root, frame);
                post.localPosition = new Vector3(x, 1.3f, 0f);
                post.localScale = new Vector3(0.22f, 2.6f, 0.22f);
            }

            var lintel = ClientArenaVisuals.Piece(PrimitiveType.Cube, root, frame);
            lintel.localPosition = new Vector3(0f, 2.65f, 0f);
            lintel.localScale = new Vector3(2.44f, 0.22f, 0.22f);

            // El cartel verde de salida de emergencia, prendido.
            var sign = ClientArenaVisuals.Piece(PrimitiveType.Cube, root,
                ClientArenaVisuals.Unlit("zona_cartel_salida", colour));
            sign.localPosition = new Vector3(0f, 3.05f, 0f);
            sign.localScale = new Vector3(1.4f, 0.5f, 0.1f);
            SignText(root, "SALIDA", new Vector3(0f, 3.05f, 0f), 0.06f, 3.2f, Color.white);

            prop.Flicker = PointLight(root, new Vector3(0f, 2.4f, 0f), colour, 7f, 1.6f);
            prop.FlickerAmount = 0.05f;
        }

        // ── Piezas comunes ───────────────────────────────────────────────────────────────────

        /// <summary>
        /// El cartel flotante: el nombre arriba y lo que hace abajo, en el color de la zona. Mira
        /// siempre a la camara, para leerse desde cualquier lado.
        /// </summary>
        static Transform Label(Transform root, ZoneKind kind, Color colour)
        {
            var go = new GameObject("Cartel");
            go.transform.SetParent(root, false);
            // La salida ya tiene su cartel en la puerta: el flotante va mas arriba para no pisarlo.
            float height = kind == ZoneKind.Extraction ? k_LabelHeight + 0.6f : k_LabelHeight;
            go.transform.localPosition = new Vector3(0f, height, 0f);

            var text = go.AddComponent<TextMeshPro>();
            string hex = ColorUtility.ToHtmlStringRGB(colour);
            text.text = $"<b>{ZoneRules.TitleFor(kind)}</b>\n<size=80%><color=#{hex}>{ZoneRules.EffectFor(kind)}</color></size>";
            text.fontSize = 4.5f;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.color = Color.white;
            text.rectTransform.sizeDelta = new Vector2(6f, 1.4f);
            // Contorno oscuro: el cartel cae sobre pasto, tierra o chapa, y sin borde se pierde.
            text.outlineWidth = 0.25f;
            text.outlineColor = new Color32(0, 0, 0, 220);
            return go.transform;
        }

        static Transform Icon(Transform root, ZoneProp prop)
        {
            var icon = new GameObject("Icono").transform;
            icon.SetParent(root, false);
            icon.localPosition = new Vector3(0f, k_IconHeight, 0f);
            prop.Icon = icon;
            return icon;
        }

        static void Bar(Transform parent, Material material, Vector3 size)
        {
            var bar = ClientArenaVisuals.Piece(PrimitiveType.Cube, parent, material);
            bar.localScale = size;
        }

        /// <summary>Una flecha "&gt;" de dos palitos, corrida <paramref name="offset"/> en X.</summary>
        static void Chevron(Transform parent, Material material, float offset)
        {
            foreach (var sign in new[] { -1f, 1f })
            {
                var arm = ClientArenaVisuals.Piece(PrimitiveType.Cube, parent, material);
                arm.localPosition = new Vector3(offset, sign * 0.14f, 0f);
                arm.localRotation = Quaternion.Euler(0f, 0f, -sign * 45f);
                arm.localScale = new Vector3(0.42f, 0.13f, 0.13f);
            }
        }

        /// <summary>Texto pegado a las dos caras de un cartel plano.</summary>
        static void SignText(Transform root, string content, Vector3 centre, float halfDepth, float size, Color colour)
        {
            foreach (var side in new[] { -1f, 1f })
            {
                var go = new GameObject("Texto");
                go.transform.SetParent(root, false);
                go.transform.localPosition = centre + new Vector3(0f, 0f, side * (halfDepth + 0.01f));
                go.transform.localRotation = Quaternion.Euler(0f, side > 0f ? 180f : 0f, 0f);
                var text = go.AddComponent<TextMeshPro>();
                text.text = content;
                text.fontSize = size;
                text.fontStyle = FontStyles.Bold;
                text.alignment = TextAlignmentOptions.Center;
                text.enableWordWrapping = false;
                text.color = colour;
                text.rectTransform.sizeDelta = new Vector2(1.4f, 0.5f);
            }
        }

        static Light PointLight(Transform root, Vector3 at, Color colour, float range, float intensity)
        {
            var light = new GameObject("Luz").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = at;
            light.type = LightType.Point;
            light.color = colour;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            return light;
        }

        /// <summary>
        /// Humo que sube: <paramref name="spread"/> es el radio de donde sale, y
        /// <paramref name="size"/> el tamaño de cada bocanada.
        /// </summary>
        static void Smoke(Transform root, Vector3 at, Color colour, float rate, float size, float spread)
        {
            var host = new GameObject("Humo");
            host.transform.SetParent(root, false);
            host.transform.localPosition = at;

            var system = host.AddComponent<ParticleSystem>();
            system.Stop();

            var main = system.main;
            main.startLifetime = 2.4f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = colour;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 120;
            main.playOnAwake = false;

            var emission = system.emission;
            emission.rateOverTime = rate;

            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = spread;
            shape.rotation = new Vector3(90f, 0f, 0f);

            // Los tres ejes en el mismo modo: Unity lo exige y si no llena el log cada frame
            // (ver la nota en ClientZoneVisuals.AddParticles).
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            velocity.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

            var colourOverLife = system.colorOverLifetime;
            colourOverLife.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            colourOverLife.color = new ParticleSystem.MinMaxGradient(gradient);

            var sizeOverLife = system.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 1.6f)));

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.material = ClientZoneVisuals.BuildMoteMaterial();

            system.Play();
        }
    }

    /// <summary>
    /// Lo que se mueve del modelo de una zona: el icono que flota y gira, el cartel que mira a la
    /// camara, la luz que titila, y la escala que crece al aparecer y se achica al vencer.
    /// </summary>
    public class ZoneProp : MonoBehaviour
    {
        public Transform Icon;
        public Transform Label;
        public Light Flicker;
        public float FlickerAmount = 0.25f;

        /// <summary>Si el icono es texto: gira de frente a la camara en vez de dar vueltas.</summary>
        public bool IconFacesCamera;

        /// <summary>De 1 a 0 en los ultimos segundos de la zona; lo escribe <see cref="ClientZoneVisuals"/>.</summary>
        public float Fade = 1f;

        const float k_PopSeconds = 0.45f;

        float m_Born;
        float m_BaseIntensity;
        Vector3 m_IconBase;
        Transform[] m_Pulses = new Transform[0];
        Vector3[] m_PulseBase = new Vector3[0];

        public void AddPulse(Transform target)
        {
            int n = m_Pulses.Length;
            System.Array.Resize(ref m_Pulses, n + 1);
            System.Array.Resize(ref m_PulseBase, n + 1);
            m_Pulses[n] = target;
            m_PulseBase[n] = target.localScale;
        }

        void Start()
        {
            m_Born = Time.time;
            if (Flicker != null) m_BaseIntensity = Flicker.intensity;
            if (Icon != null) m_IconBase = Icon.localPosition;
        }

        void LateUpdate()
        {
            float t = Time.time;

            // Aparece con un rebote corto y se va achicando con la zona.
            float pop = Mathf.Clamp01((t - m_Born) / k_PopSeconds);
            float grow = 1f + 2.7f * Mathf.Pow(pop - 1f, 3f) + 1.7f * Mathf.Pow(pop - 1f, 2f); // ease-out-back
            transform.localScale = Vector3.one * Mathf.Max(0.001f, Mathf.Min(grow, Mathf.SmoothStep(0f, 1f, Fade)));

            var camera = Camera.main;

            if (Icon != null)
            {
                Icon.localPosition = m_IconBase + Vector3.up * (Mathf.Sin(t * 2f) * 0.15f);
                if (IconFacesCamera && camera != null)
                {
                    Icon.rotation = camera.transform.rotation;
                }
                else
                {
                    Icon.localRotation = Quaternion.Euler(0f, t * 90f, 0f);
                }
            }

            if (Label != null && camera != null)
            {
                Label.rotation = camera.transform.rotation;
            }

            if (Flicker != null)
            {
                float noise = Mathf.PerlinNoise(t * 6f, m_Born) - 0.5f;
                Flicker.intensity = m_BaseIntensity * (1f + noise * 2f * FlickerAmount) * Fade;
            }

            for (int i = 0; i < m_Pulses.Length; i++)
            {
                if (m_Pulses[i] == null) continue;
                float wobble = 1f + Mathf.Sin(t * 13f + i * 2.1f) * 0.18f;
                m_Pulses[i].localScale = m_PulseBase[i] * wobble;
            }
        }
    }
}
