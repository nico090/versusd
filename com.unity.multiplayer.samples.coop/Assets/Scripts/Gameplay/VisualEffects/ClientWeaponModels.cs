using System.Collections.Generic;
using UnityEngine;
using VersusD.Gameplay.Configuration;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Los fierros de la extraccion, armados de primitivas: el revolver, la escopeta de dos caños y
    /// el bengalero. Cada uno con su silueta para reconocerlo de lejos (corto y con tambor, largo
    /// con culata de madera, panzon y naranja), y con el material toon de los personajes para que
    /// la luz les pegue igual que al cuerpo.
    /// </summary>
    /// <remarks>
    /// Medidas en metros, en el espacio de <c>root</c>: el caño para +z, arriba +y, y la mano
    /// agarrando la culata en el origen. Quien lo llama pone a <c>root</c> en la mano y alineado
    /// con el personaje (ver <c>ClientBarraTint.Gun</c>).
    /// </remarks>
    static class ClientWeaponModels
    {
        static readonly Color k_Steel = new Color(0.16f, 0.17f, 0.20f);
        static readonly Color k_SteelLight = new Color(0.36f, 0.38f, 0.42f);
        static readonly Color k_Wood = new Color(0.45f, 0.27f, 0.13f);
        static readonly Color k_WoodDark = new Color(0.30f, 0.17f, 0.08f);
        static readonly Color k_Orange = new Color(1f, 0.46f, 0.10f);
        static readonly Color k_Black = new Color(0.08f, 0.08f, 0.09f);


        /// <param name="toonSource">Un material del personaje, para copiarle el shader (null: Lit).</param>
        public static void Build(Transform root, Weapon weapon, Material toonSource)
        {
            switch (weapon)
            {
                case Weapon.Revolver:
                {
                    // El revolver de verdad es chico: en estos cuerpos cabezones no se leia.
                    var big = new GameObject("Revolver").transform;
                    big.SetParent(root, false);
                    big.localScale = Vector3.one * k_RevolverScale;
                    Revolver(big, toonSource);
                    Muzzle(big, 0.045f, 0.2f);
                    break;
                }
                case Weapon.Escopeta: Escopeta(root, toonSource); Muzzle(root, 0.05f, 0.56f); break;
                case Weapon.Bengalero: Bengalero(root, toonSource); Muzzle(root, 0.05f, 0.21f); break;
            }
        }

        const string k_MuzzleName = "Boca";
        const float k_RevolverScale = 1.35f;

        static void Muzzle(Transform root, float y, float z)
        {
            var muzzle = new GameObject(k_MuzzleName).transform;
            muzzle.SetParent(root, false);
            muzzle.localPosition = new Vector3(0f, y, z);
        }

        /// <summary>
        /// La boca del arma que <paramref name="character"/> tiene en la mano, para que el tiro
        /// salga de ahi y no del medio del pecho. False si no la tiene en la mano (guardada o sin arma).
        /// </summary>
        public static bool TryGetMuzzle(Transform character, out Vector3 position)
        {
            foreach (var held in character.GetComponentsInChildren<Held>())
            {
                Transform muzzle = null;
                foreach (var t in held.GetComponentsInChildren<Transform>())
                {
                    if (t.name == k_MuzzleName) { muzzle = t; break; }
                }

                if (muzzle == null) continue;
                position = muzzle.position;
                return true;
            }

            position = default;
            return false;
        }

        /// <summary>
        /// Acomoda el arma en la mano cada frame. Cuelga del hueso de la mano (asi la sigue cuando
        /// el brazo se mueve), pero la orientacion de ese hueso cambia con cada animacion: si se
        /// queda con la del hueso, el caño termina apuntando al piso o adentro del puño. Aca va
        /// delante del puño y siempre para donde mira el personaje.
        /// </summary>
        public class Held : MonoBehaviour
        {
            Transform m_Hand;
            Transform m_Forearm;
            Transform m_Character;

            void Start()
            {
                m_Hand = transform.parent;
                m_Forearm = m_Hand != null ? m_Hand.parent : null;
                m_Character = transform.root;
                LateUpdate();
            }

            void LateUpdate()
            {
                if (m_Hand == null || m_Forearm == null) return;

                // Los huesos van de la muñeca a los nudillos siguiendo el antebrazo: el centro del
                // puño queda un tercio del antebrazo mas alla de la muñeca, y su radio es parecido.
                Vector3 arm = m_Hand.position - m_Forearm.position;
                float forearm = arm.magnitude;
                if (forearm < 1e-4f) return;
                Vector3 fist = m_Hand.position + arm * 0.33f;

                var facing = m_Character.rotation;
                transform.rotation = facing;
                // La culata en el frente del puño (la mano la agarra desde atras) y un poco abajo,
                // asi el caño y el tambor quedan afuera de la mano gruesa.
                transform.position = fist + facing * new Vector3(0.04f * forearm, -0.2f * forearm, 0.42f * forearm);
            }
        }

        // ── Revolver: corto, caño fino, tambor y culata de madera ────────────────────────────

        static void Revolver(Transform root, Material toon)
        {
            var steel = Paint(toon, k_Steel);
            var light = Paint(toon, k_SteelLight);
            var wood = Paint(toon, k_Wood);

            Tube(root, steel, new Vector3(0f, 0.045f, 0.11f), 0.022f, 0.17f);              // caño
            Box(root, steel, new Vector3(0f, 0.062f, 0.11f), new Vector3(0.012f, 0.012f, 0.17f)); // nervio de arriba
            Box(root, light, new Vector3(0f, 0.072f, 0.19f), new Vector3(0.008f, 0.014f, 0.01f)); // mira
            Tube(root, light, new Vector3(0f, 0.04f, 0.005f), 0.036f, 0.055f);             // tambor
            Box(root, steel, new Vector3(0f, 0.035f, -0.02f), new Vector3(0.032f, 0.055f, 0.07f)); // armazon
            Box(root, steel, new Vector3(0f, 0.07f, -0.05f), new Vector3(0.014f, 0.025f, 0.02f), -30f); // martillo
            Box(root, wood, new Vector3(0f, -0.025f, -0.055f), new Vector3(0.03f, 0.095f, 0.042f), 18f); // culata, inclinada para atras
            Box(root, steel, new Vector3(0f, -0.004f, 0.005f), new Vector3(0.008f, 0.008f, 0.05f)); // guardamonte
            Box(root, light, new Vector3(0f, 0.01f, -0.005f), new Vector3(0.006f, 0.022f, 0.006f), 12f); // gatillo
        }

        // ── Escopeta: dos caños largos, corredera y culata de madera por el antebrazo ────────

        static void Escopeta(Transform root, Material toon)
        {
            var steel = Paint(toon, k_Steel);
            var light = Paint(toon, k_SteelLight);
            var wood = Paint(toon, k_Wood);
            var dark = Paint(toon, k_WoodDark);

            Tube(root, steel, new Vector3(-0.019f, 0.05f, 0.31f), 0.018f, 0.5f);          // caño izquierdo
            Tube(root, steel, new Vector3(0.019f, 0.05f, 0.31f), 0.018f, 0.5f);           // caño derecho
            Box(root, light, new Vector3(0f, 0.072f, 0.55f), new Vector3(0.008f, 0.01f, 0.01f)); // mira de bolita
            Box(root, wood, new Vector3(0f, 0.022f, 0.24f), new Vector3(0.056f, 0.04f, 0.17f)); // corredera
            Box(root, steel, new Vector3(0f, 0.04f, 0.0f), new Vector3(0.05f, 0.065f, 0.15f));   // cajon de mecanismos
            Box(root, wood, new Vector3(0f, -0.02f, -0.045f), new Vector3(0.036f, 0.08f, 0.05f), 15f); // empuñadura
            Box(root, wood, new Vector3(0f, 0.0f, -0.2f), new Vector3(0.044f, 0.085f, 0.24f), -7f); // culata
            Box(root, dark, new Vector3(0f, -0.01f, -0.325f), new Vector3(0.048f, 0.105f, 0.02f), -7f); // cantonera
            Box(root, steel, new Vector3(0f, 0.0f, 0.025f), new Vector3(0.008f, 0.008f, 0.06f)); // guardamonte
        }

        // ── Bengalero: panzon, naranja, boca ancha ───────────────────────────────────────────

        static void Bengalero(Transform root, Material toon)
        {
            var orange = Paint(toon, k_Orange);
            var black = Paint(toon, k_Black);
            var steel = Paint(toon, k_SteelLight);

            Tube(root, orange, new Vector3(0f, 0.05f, 0.1f), 0.042f, 0.17f);              // caño ancho
            Tube(root, black, new Vector3(0f, 0.05f, 0.19f), 0.046f, 0.022f);             // aro de la boca
            Tube(root, black, new Vector3(0f, 0.05f, 0.2f), 0.028f, 0.012f);              // la boca, oscura
            Box(root, orange, new Vector3(0f, 0.04f, -0.01f), new Vector3(0.05f, 0.07f, 0.08f)); // cuerpo
            Tube(root, steel, new Vector3(0f, 0.025f, 0.03f), 0.009f, 0.062f, sideways: true); // bisagra
            Box(root, orange, new Vector3(0f, -0.03f, -0.035f), new Vector3(0.04f, 0.105f, 0.05f), 14f); // culata
            Box(root, black, new Vector3(0f, -0.015f, -0.04f), new Vector3(0.042f, 0.05f, 0.052f), 14f); // grip de goma
            Box(root, black, new Vector3(0f, -0.004f, 0.02f), new Vector3(0.008f, 0.008f, 0.055f)); // guardamonte
            Box(root, black, new Vector3(0f, 0.08f, -0.045f), new Vector3(0.016f, 0.024f, 0.018f), -25f); // martillo
        }

        // ── Piezas ────────────────────────────────────────────────────────────────────────────

        static void Box(Transform root, Material material, Vector3 position, Vector3 size, float pitch = 0f)
        {
            var t = Piece(PrimitiveType.Cube, root, material);
            t.localPosition = position;
            t.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            t.localScale = size;
        }

        /// <summary>Un cilindro a lo largo del caño (+z), o de costado (x) si <paramref name="sideways"/>.</summary>
        static void Tube(Transform root, Material material, Vector3 position, float radius, float length, bool sideways = false)
        {
            var t = Piece(PrimitiveType.Cylinder, root, material);
            t.localPosition = position;
            // El cilindro de Unity mide 2 de alto sobre y, con radio 0.5.
            t.localRotation = sideways ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(90f, 0f, 0f);
            t.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
        }

        static Transform Piece(PrimitiveType type, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = "Pieza";
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterial = material;
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        /// <summary>
        /// Una copia del material del personaje (el toon) en un color liso: asi el arma tiene la
        /// misma luz y el mismo borde que el cuerpo, en vez de verse como una mancha plana.
        /// </summary>
        static Material Paint(Material source, Color colour)
        {
            return ClientToonPaint.Paint(colour, source, "Fierro");
        }
    }
}
