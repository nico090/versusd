using UnityEngine;
using VersusD.Gameplay.Configuration;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// La lamina de personajes aplicada a los modelos: cada puesto con su silueta y su pelo o
    /// gorro, para que se reconozca sin color (docs/ARTE.md, "silueta por puesto").
    /// </summary>
    /// <remarks>
    /// <para>El Caudillo ancho y bajo con piluso; el Chucky alto y finito con gorra; el Turro
    /// compacto con vincha; el Gacho finito con gorro de lana. Los gorros van en los colores del
    /// club.</para>
    ///
    /// <para>Solo cliente y en runtime. La silueta es una escala sobre la raiz grafica (la del
    /// Animator), no sobre los huesos: los pases de Editor que reescriben huesos estan prohibidos
    /// (ver BodyProportionPass) y una escala de raiz no se pelea con ninguna animacion. La escala
    /// original se guarda en un marcador, asi aplicar dos veces no la acumula.</para>
    ///
    /// <para>El gorro se arma sobre la malla de la cabeza de cada clase (ver
    /// <see cref="ClientHeadwear"/>), no con numeros por personaje.</para>
    /// </remarks>
    static class ClientCharacterLook
    {
        public const string HairName = "Pelo";

        enum Puesto { Unknown, Caudillo, Chucky, Turro, Gacho }

        /// <summary>
        /// Cuanto se achica la cabeza respecto de la de fabrica: cabezas mas chicas, cuerpos mas
        /// estilizados. La cabeza cuelga del cuello por su base, asi que achicarla no la despega;
        /// el gorro es hijo de la cabeza y se achica con ella.
        /// </summary>
        const float k_HeadScale = 0.7f;

        /// <summary>Recuerda la escala de fabrica de la cabeza, para no acumular al aplicar dos veces.</summary>
        class HeadMarker : MonoBehaviour
        {
            public Vector3 BaseScale;
            public Vector3 BasePosition;
        }

        /// <summary>Recuerda la escala de fabrica de la raiz grafica.</summary>
        class Marker : MonoBehaviour
        {
            public Vector3 BaseScale;
            public Puesto Puesto;
        }

        /// <param name="primary">Color principal del club, para el gorro.</param>
        /// <param name="secondary">Color secundario del club.</param>
        /// <param name="headwear">El gorro comprado, si hay: reemplaza al del puesto.</param>
        public static void Apply(GameObject character, Color primary, Color secondary, Garment headwear = Garment.None)
        {
            var animator = character.GetComponentInChildren<Animator>(true);
            if (animator == null) return;

            var marker = animator.GetComponent<Marker>();
            if (marker == null)
            {
                marker = animator.gameObject.AddComponent<Marker>();
                marker.BaseScale = animator.transform.localScale;
                marker.Puesto = Detect(character.transform);
            }

            if (marker.Puesto == Puesto.Unknown) return;

            animator.transform.localScale = Vector3.Scale(marker.BaseScale, Silhouette(marker.Puesto));
            ShrinkHeads(character.transform);
            Hair(character, marker.Puesto, primary, secondary, headwear);
        }

        /// <summary>Ancho (x, z) y alto (y) de cada puesto, relativos al cuerpo comun.</summary>
        /// <summary>
        /// El tono de piel del puesto, el de la lamina de personajes (docs/ARTE.md). Para un
        /// cuerpo que no es de ningun puesto, un tono medio.
        /// </summary>
        public static Color SkinFor(GameObject character)
        {
            var animator = character.GetComponentInChildren<Animator>(true);
            var marker = animator != null ? animator.GetComponent<Marker>() : null;
            var puesto = marker != null ? marker.Puesto : Detect(character.transform);
            switch (puesto)
            {
                case Puesto.Caudillo: return new Color32(0xC9, 0x8B, 0x5F, 255);
                case Puesto.Chucky: return new Color32(0xE0, 0xAC, 0x7E, 255);
                case Puesto.Turro: return new Color32(0x8D, 0x5A, 0x3B, 255);
                case Puesto.Gacho: return new Color32(0xF1, 0xC4, 0x9A, 255);
                default: return new Color32(0xD9, 0xA2, 0x73, 255);
            }
        }

        /// <summary>Un numero por puesto, para la clave del cache de texturas.</summary>
        public static int PuestoIndex(GameObject character)
        {
            var animator = character.GetComponentInChildren<Animator>(true);
            var marker = animator != null ? animator.GetComponent<Marker>() : null;
            return (int)(marker != null ? marker.Puesto : Detect(character.transform));
        }

        /// <summary>Achica todas las cabezas KayKit del personaje (las dos variantes, chico y chica).</summary>
        internal static void ShrinkHeads(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "KayKitHead") continue;
                if (!t.TryGetComponent(out HeadMarker head))
                {
                    head = t.gameObject.AddComponent<HeadMarker>();
                    head.BaseScale = t.localScale;
                    head.BasePosition = t.localPosition;
                }

                t.localScale = head.BaseScale * k_HeadScale;

                // El pivote queda un poco arriba del menton: achicar sobre el subiria la cabeza y
                // abriria una rendija en el cuello. Se baja lo que sube el punto mas bajo.
                float lowest = 0f;
                foreach (var filter in t.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh != null && filter.transform.parent == t)
                    {
                        lowest = Mathf.Min(lowest, filter.sharedMesh.bounds.min.y);
                    }
                }

                t.localPosition = head.BasePosition
                                  + t.localRotation * Vector3.up * (lowest * head.BaseScale.y * (1f - k_HeadScale));
            }
        }

        static Vector3 Silhouette(Puesto puesto)
        {
            switch (puesto)
            {
                case Puesto.Caudillo: return new Vector3(1.16f, 0.97f, 1.10f);
                case Puesto.Chucky: return new Vector3(0.92f, 1.10f, 0.92f);
                case Puesto.Turro: return new Vector3(1.02f, 0.90f, 1.02f);
                case Puesto.Gacho: return new Vector3(0.86f, 1.02f, 0.88f);
                default: return Vector3.one;
            }
        }

        static Puesto Detect(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n.StartsWith("Bone_")) continue;
                if (n.Contains("Tank")) return Puesto.Caudillo;
                if (n.Contains("Archer")) return Puesto.Chucky;
                if (n.Contains("Mage")) return Puesto.Turro;
                if (n.Contains("Rogue")) return Puesto.Gacho;
            }

            return Puesto.Unknown;
        }

        // ── Gorros ────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// El gorro de barra de cada puesto, sobre la cabeza KayKit (que ya trae su pelo modelado):
        /// piluso el Caudillo, gorra el Chucky, vincha el Turro (asi se le ve el rodete) y gorro de
        /// lana el Gacho. Los sombreros de fantasia de esas cabezas se apagan.
        /// </summary>
        static void Hair(GameObject character, Puesto puesto, Color primary, Color secondary, Garment headwear)
        {
            Transform kaykit = Find(character.transform, "KayKitHead");
            if (kaykit == null) return;

            Transform head = null;
            foreach (var filter in kaykit.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = filter.name;
                if (Ours(filter.transform, kaykit)) continue;
                if (n.Contains("Hat") || n.Contains("Helmet"))
                {
                    if (filter.TryGetComponent(out Renderer hat)) hat.enabled = false;
                    continue;
                }

                if (head == null && n.Contains("Head")) head = filter.transform;
            }

            if (head == null) return;

            var old = head.Find(HairName);
            if (old != null) Object.Destroy(old.gameObject);

            // El gorro comprado manda sobre el del puesto.
            var style = headwear == Garment.GorroLana ? ClientHeadwear.Style.Lana
                : headwear == Garment.GorraVisera ? ClientHeadwear.Style.Gorra
                : puesto == Puesto.Caudillo ? ClientHeadwear.Style.Piluso
                : puesto == Puesto.Chucky ? ClientHeadwear.Style.Gorra
                : puesto == Puesto.Turro ? ClientHeadwear.Style.Vincha
                : ClientHeadwear.Style.Lana;
            ClientHeadwear.Put(head, style, primary, secondary, HairName);
        }

        static bool Ours(Transform t, Transform stop)
        {
            for (; t != null && t != stop; t = t.parent)
            {
                if (t.name == HairName || t.name == "Bufanda" || t.name == ClientFootballProps.ContainerName) return true;
            }

            return false;
        }

        static void Piece(PrimitiveType type, Transform parent, Material material, Vector3 position, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterial = material;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = Find(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
        }
    }
}
