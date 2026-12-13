using System.Collections.Generic;
using UnityEngine;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Cliente: le cambia el cubo de fabrica a una pieza por una caja con los bordes redondeados
    /// (y, si se pide, la parte de arriba angostada, como la cabina de un auto). Lo cuadrado era lo
    /// que mas delataba el "hecho con cubos"; un bisel chico ya lo vuelve un objeto dibujado.
    /// </summary>
    /// <remarks>
    /// <para>Se agrega al crear la pieza y actua en <c>Start</c>, cuando quien la armo ya le puso
    /// la escala: el bisel se arma en metros del mundo (igual de redondo en un contenedor que en un
    /// ladrillo) y despues se divide por la escala, asi la pieza no cambia de tamaño ni de UV.</para>
    ///
    /// <para>Las mallas se comparten por tamaño (redondeado al centimetro): cien cajones iguales son
    /// una sola malla.</para>
    /// </remarks>
    public class ClientRoundedBox : MonoBehaviour
    {
        /// <summary>Radio del bisel, en metros. Se achica solo si la pieza es mas finita.</summary>
        public float Radius = 0.08f;

        /// <summary>Cuanto se angosta la cara de arriba a lo largo de Z (1 = nada; 0,6 = cabina).</summary>
        public float Taper = 1f;

        static readonly Dictionary<(Vector3Int, int, int), Mesh> s_Meshes = new Dictionary<(Vector3Int, int, int), Mesh>();

        void Start()
        {
            if (!TryGetComponent(out MeshFilter filter)) return;
            var scale = transform.lossyScale;
            var size = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            if (size.x < 1e-4f || size.y < 1e-4f || size.z < 1e-4f) return;
            filter.sharedMesh = Build(size, Radius, Taper);
        }

        /// <summary>Una caja de lado 1 (como el cubo de fabrica) que, escalada a <paramref name="size"/>, queda con bisel de <paramref name="radius"/> metros.</summary>
        public static Mesh Build(Vector3 size, float radius, float taper = 1f)
        {
            var key = (Vector3Int.RoundToInt(size * 100f), Mathf.RoundToInt(radius * 1000f), Mathf.RoundToInt(taper * 100f));
            if (s_Meshes.TryGetValue(key, out var cached) && cached != null) return cached;

            var half = size * 0.5f;
            float r = Mathf.Min(radius, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 0.9f);
            var inner = half - Vector3.one * r;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            // Las seis caras, cada una como una grilla con lineas cerca de los bordes; despues cada
            // vertice se empuja a la esquina redondeada.
            Face(Vector3.right, Vector3.forward, Vector3.up);
            Face(Vector3.left, Vector3.back, Vector3.up);
            Face(Vector3.up, Vector3.right, Vector3.forward);
            Face(Vector3.down, Vector3.right, Vector3.back);
            Face(Vector3.forward, Vector3.left, Vector3.up);
            Face(Vector3.back, Vector3.right, Vector3.up);

            void Face(Vector3 normal, Vector3 u, Vector3 v)
            {
                float hu = Vector3.Scale(half, Abs(u)).magnitude, hv = Vector3.Scale(half, Abs(v)).magnitude;
                float hn = Vector3.Scale(half, Abs(normal)).magnitude;
                var cu = Lines(hu, r);
                var cv = Lines(hv, r);
                int start = vertices.Count;
                for (int j = 0; j < cv.Length; j++)
                for (int i = 0; i < cu.Length; i++)
                {
                    var p = normal * hn + u * cu[i] + v * cv[j];
                    var clamped = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y),
                        Mathf.Clamp(p.z, -inner.z, inner.z));
                    var dir = p - clamped;
                    var n = dir.sqrMagnitude > 1e-10f ? dir.normalized : normal;
                    var q = clamped + n * r;

                    // La cara de arriba, angostada a lo largo de Z: parabrisas y luneta inclinados.
                    if (taper < 0.999f)
                    {
                        float k = Mathf.InverseLerp(-half.y, half.y, q.y);
                        q.z *= Mathf.Lerp(1f, taper, k);
                    }

                    vertices.Add(new Vector3(q.x / size.x, q.y / size.y, q.z / size.z));
                    normals.Add(n);
                    uvs.Add(new Vector2((cu[i] + hu) / (2f * hu), (cv[j] + hv) / (2f * hv)));
                }

                for (int j = 0; j < cv.Length - 1; j++)
                for (int i = 0; i < cu.Length - 1; i++)
                {
                    int a = start + j * cu.Length + i;
                    int b = a + 1, c = a + cu.Length, d = c + 1;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }

            var mesh = new Mesh { name = "CajaRedondeada" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            if (taper < 0.999f)
            {
                // Con la cara angostada las normales del bisel ya no son exactas: se recalculan.
                mesh.RecalculateNormals();
            }
            else
            {
                // Las normales van en el espacio de la caja de lado 1: se corrigen por la escala
                // para que, escaladas, queden como las del bisel en metros.
                for (int i = 0; i < normals.Count; i++)
                {
                    var n = normals[i];
                    normals[i] = new Vector3(n.x * size.x, n.y * size.y, n.z * size.z).normalized;
                }

                mesh.SetNormals(normals);
            }

            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            s_Meshes[key] = mesh;
            return mesh;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>Las lineas de la grilla a lo largo de un lado: tres por bisel y nada en el medio.</summary>
        static float[] Lines(float h, float r)
        {
            if (r < 1e-4f) return new[] { -h, h };
            return new[] { -h, -h + r * 0.29f, -h + r, h - r, h - r * 0.29f, h };
        }
    }
}
