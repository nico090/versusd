using System.Collections.Generic;
using UnityEngine;
using VersusD.Gameplay.Configuration;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Lo que se ve de un disparo: el fogonazo, la estela de la bala y la bengala con su fuego en
    /// el piso. Solo cliente, armado con primitivas en runtime: no hay prefab ni asset que mantener
    /// alineado con el servidor dedicado.
    /// </summary>
    /// <remarks>
    /// El servidor ya decidio donde pego todo y lo mando en el pedido de la accion; esto solo dibuja.
    /// Los colores siguen la paleta de docs/ARTE.md: crema para la bala, rojo filete y oro para el
    /// fuego.
    /// </remarks>
    public static class ClientFirearmFx
    {
        static readonly Color k_Tracer = new Color(1f, 0.93f, 0.75f, 0.9f);
        static readonly Color k_Flash = new Color(1f, 0.78f, 0.25f, 0.95f);
        static readonly Color k_Flare = new Color(1f, 0.35f, 0.15f, 1f);
        static readonly Color k_Fire = new Color(1f, 0.42f, 0.10f, 0.45f);

        static readonly Dictionary<Color, Material> s_Materials = new Dictionary<Color, Material>();

        static Material Mat(Color color)
        {
            if (!s_Materials.TryGetValue(color, out var material) || material == null)
            {
                material = ClientZoneVisuals.BuildMaterial(color);
                s_Materials[color] = material;
            }

            return material;
        }

        /// <summary>Un tiro: fogonazo en la boca y la estela hasta donde llego.</summary>
        public static void Shot(Vector3 from, Vector3 to, float width = 0.06f)
        {
            Flash(from);
            Tracer(from, to, width);
        }

        public static void Tracer(Vector3 from, Vector3 to, float width)
        {
            var go = new GameObject("Estela");
            var line = go.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startWidth = width;
            line.endWidth = width * 0.4f;
            line.sharedMaterial = Mat(k_Tracer);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.AddComponent<Fade>().Life = 0.09f;
        }

        public static void Flash(Vector3 at)
        {
            var go = Piece(PrimitiveType.Sphere, k_Flash);
            go.name = "Fogonazo";
            go.transform.position = at;
            go.transform.localScale = Vector3.one * 0.35f;
            go.AddComponent<Fade>().Life = 0.06f;
        }

        /// <summary>La bengala: vuela en arco hasta <paramref name="to"/> y deja el fuego.</summary>
        public static void Flare(Vector3 from, Vector3 to)
        {
            Flash(from);
            var go = Piece(PrimitiveType.Sphere, k_Flare);
            go.name = "Bengala";
            go.transform.position = from;
            go.transform.localScale = Vector3.one * 0.25f;
            var flight = go.AddComponent<FlareFlight>();
            flight.From = from;
            flight.To = to;
            flight.Seconds = WeaponRules.FlareTravelSeconds(Vector3.Distance(from, to));
        }

        static void Fire(Vector3 at)
        {
            var go = Piece(PrimitiveType.Cylinder, k_Fire);
            go.name = "Fuego";
            // Apoyado en el piso: la bengala cae a la altura del pecho, el fuego va abajo.
            go.transform.position = new Vector3(at.x, Ground(at) + 0.03f, at.z);
            go.transform.localScale = new Vector3(WeaponRules.FireRadius * 2f, 0.02f, WeaponRules.FireRadius * 2f);
            go.AddComponent<Flicker>();
            go.AddComponent<Fade>().Life = WeaponRules.FireSeconds;
        }

        static float Ground(Vector3 at)
        {
            if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out var hit, 6f, LayerMask.GetMask("Environment", "Default"),
                    QueryTriggerInteraction.Ignore))
            {
                return hit.point.y;
            }

            return at.y - 1.1f;
        }

        static GameObject Piece(PrimitiveType type, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterial = Mat(color);
            return go;
        }

        /// <summary>Se borra solo despues de <see cref="Life"/> segundos.</summary>
        class Fade : MonoBehaviour
        {
            public float Life = 0.1f;

            void Update()
            {
                Life -= Time.deltaTime;
                if (Life <= 0f) Destroy(gameObject);
            }
        }

        /// <summary>El fuego late un poco para que se lea como fuego y no como una mancha.</summary>
        class Flicker : MonoBehaviour
        {
            Vector3 m_Base;

            void Start() => m_Base = transform.localScale;

            void Update()
            {
                float k = 1f + 0.06f * Mathf.Sin(Time.time * 23f) + 0.04f * Mathf.Sin(Time.time * 37f);
                transform.localScale = new Vector3(m_Base.x * k, m_Base.y, m_Base.z * k);
            }
        }

        class FlareFlight : MonoBehaviour
        {
            public Vector3 From;
            public Vector3 To;
            public float Seconds;
            float m_Elapsed;

            void Update()
            {
                m_Elapsed += Time.deltaTime;
                float t = Seconds <= 0f ? 1f : Mathf.Clamp01(m_Elapsed / Seconds);
                // Un arco chato: sube un metro en el medio.
                transform.position = Vector3.Lerp(From, To, t) + Vector3.up * (4f * t * (1f - t));
                if (t < 1f) return;
                Fire(To);
                Destroy(gameObject);
            }
        }
    }
}
