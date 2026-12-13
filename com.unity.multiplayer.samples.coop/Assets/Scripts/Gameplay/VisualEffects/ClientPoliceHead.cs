using System.Collections.Generic;
using UnityEngine;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Los enemigos eran esqueletos (cabezas KayKit de calavera). Ahora son policias: la calavera,
    /// la mandibula, la capucha y el casco se apagan, y en su lugar va una cabeza humana con la
    /// gorra de la federal.
    /// </summary>
    /// <remarks>
    /// Las cabezas humanas son mallas de los heroes, y no hay referencia a ellas desde aca: se
    /// toman de cualquier heroe que este en la escena (en la arena siempre esta, al menos, el
    /// jugador). Si todavia no hay ninguno, no cambia nada y se reintenta en la proxima pasada.
    /// </remarks>
    static class ClientPoliceHead
    {
        const string k_HeadName = "CabezaPolicia";

        static readonly HashSet<int> s_Waiting = new HashSet<int>();

        static readonly List<(Mesh mesh, Material material)> s_Donors = new List<(Mesh, Material)>();

        /// <summary>True si ya tiene la cabeza de policia puesta (o no hay calavera que cambiar).</summary>
        public static bool Apply(GameObject character, Color cap, Color visor)
        {
            Transform kaykit = Find(character.transform, "KayKitHead");
            if (kaykit == null) return true;
            if (kaykit.Find(k_HeadName) != null) return true;

            MeshFilter skull = null;
            foreach (var filter in kaykit.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.name.StartsWith("Skeleton_")) continue;
                if (skull == null && filter.name.EndsWith("_Head")) skull = filter;
            }

            if (skull == null || skull.sharedMesh == null)
            {
                Debug.Log($"[Policia] {character.name}: sin calavera para cambiar.");
                return true;
            }

            if (!TryPickDonor(character, out var donor))
            {
                if (s_Waiting.Add(character.GetInstanceID()))
                {
                    Debug.Log($"[Policia] {character.name}: todavia no hay cabeza humana en la escena; se reintenta.");
                }

                return false;
            }

            // Afuera la calavera y todo lo que cuelga de ella: mandibula, capucha, casco. Y que
            // sigan afuera: algo las volvia a prender (los policias volvian a tener calavera).
            if (!character.TryGetComponent(out SkullHider hider)) hider = character.AddComponent<SkullHider>();
            hider.Track(kaykit);

            var head = new GameObject(k_HeadName).transform;
            head.SetParent(kaykit, false);
            head.gameObject.layer = skull.gameObject.layer;
            head.gameObject.AddComponent<MeshFilter>().sharedMesh = donor.mesh;
            var meshRenderer = head.gameObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = donor.material;

            // Del tamaño de la calavera (calavera y cabezas son del mismo pack: mismos ejes) y
            // centrada donde estaba ella.
            Bounds from = skull.sharedMesh.bounds, to = donor.mesh.bounds;
            float fit = to.size.y > 1e-5f ? from.size.y / to.size.y : 1f;
            var t = skull.transform;
            head.localRotation = t.localRotation;
            head.localScale = t.localScale * fit;
            head.localPosition = t.localPosition
                + t.localRotation * (Vector3.Scale(t.localScale, from.center) - Vector3.Scale(head.localScale, to.center));

            ClientHeadwear.Put(head, ClientHeadwear.Style.Gorra, cap, visor, ClientCharacterLook.HairName);

            // Cabeza chica como la de los heroes: se achica la KayKitHead, que lleva todo colgado.
            ClientCharacterLook.ShrinkHeads(character.transform);
            Debug.Log($"[Policia] {character.name}: cabeza {donor.mesh.name} en lugar de {skull.name}.");
            return true;
        }

        /// <summary>
        /// Mantiene apagadas las piezas de calavera de un policia, cuadro a cuadro: barato (unos
        /// pocos renderers por personaje) y no depende de quien las prenda.
        /// </summary>
        public class SkullHider : MonoBehaviour
        {
            readonly List<Renderer> m_Skull = new List<Renderer>();

            public void Track(Transform kaykit)
            {
                m_Skull.Clear();
                foreach (var renderer in kaykit.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.name.StartsWith("Skeleton_")) m_Skull.Add(renderer);
                }

                LateUpdate();
            }

            void LateUpdate()
            {
                for (int i = 0; i < m_Skull.Count; i++)
                {
                    var r = m_Skull[i];
                    if (r != null && r.enabled) r.enabled = false;
                }
            }
        }

        /// <summary>Una cabeza humana de un heroe de la escena; cada policia la suya, por su id.</summary>
        static bool TryPickDonor(GameObject character, out (Mesh mesh, Material material) donor)
        {
            s_Donors.RemoveAll(d => d.mesh == null);
            if (s_Donors.Count == 0)
            {
                foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    string n = filter.name;
                    if (!n.EndsWith("_Head") || n.StartsWith("Skeleton_") || filter.sharedMesh == null) continue;
                    if (filter.transform.parent == null || filter.transform.parent.name != "KayKitHead") continue;
                    if (!filter.TryGetComponent(out MeshRenderer renderer) || renderer.sharedMaterial == null) continue;
                    var entry = (filter.sharedMesh, renderer.sharedMaterial);
                    if (!s_Donors.Exists(d => d.mesh == entry.sharedMesh)) s_Donors.Add(entry);
                }

                s_Donors.Sort((a, b) => string.CompareOrdinal(a.mesh.name, b.mesh.name));
            }

            if (s_Donors.Count == 0)
            {
                donor = default;
                return false;
            }

            int index = Mathf.Abs(character.GetInstanceID()) % s_Donors.Count;
            donor = s_Donors[index];
            return true;
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }

            return null;
        }
    }
}
