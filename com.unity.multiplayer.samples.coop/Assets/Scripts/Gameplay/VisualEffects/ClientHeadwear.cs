using System.Collections.Generic;
using UnityEngine;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Los gorros de barra, hechos a la medida de cada cabeza: piluso, gorra con visera, vincha y
    /// gorro de lana con pompon, en los colores del club.
    /// </summary>
    /// <remarks>
    /// <para><b>Ajustados a la malla.</b> Desde el centro de la cabeza se tiran rayos contra su
    /// propia malla (la cabeza KayKit, que es legible) y la superficie del gorro queda un poco por
    /// encima de donde pega cada rayo. Asi el gorro calza en esa cabeza y no flota ni la atraviesa,
    /// que es lo que pasaba con las esferas sueltas de antes.</para>
    ///
    /// <para><b>Iluminados.</b> El material es una copia del de la cabeza (el toon de los
    /// personajes) con el color del club: antes era el de las zonas, transparente y sin luz, y el
    /// gorro se veia como una mancha plana.</para>
    ///
    /// <para>Todo en coordenadas de la malla de la cabeza: el gorro cuelga de ese mismo objeto, asi
    /// que hereda su escala y su giro sin cuentas. Las medidas (en fracciones del alto de la
    /// cabeza) se probaron renderizando las cuatro cabezas fuera de Unity.</para>
    /// </remarks>
    static class ClientHeadwear
    {
        public enum Style { Piluso, Gorra, Vincha, Lana }

        const int k_Segments = 28;
        const int k_Rings = 10;

        static readonly Dictionary<(int, Style), Mesh> s_Meshes = new Dictionary<(int, Style), Mesh>();
        static readonly Dictionary<(Material, Color), Material> s_Materials = new Dictionary<(Material, Color), Material>();

        /// <summary>
        /// Pone el gorro sobre <paramref name="head"/> (el objeto con la malla de la cabeza).
        /// Devuelve false si la malla no se puede leer: ahi no se pone nada, mejor que algo mal.
        /// </summary>
        public static bool Put(Transform head, Style style, Color primary, Color secondary, string name)
        {
            if (head == null || !head.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return false;
            if (!head.TryGetComponent(out Renderer headRenderer)) return false;

            var mesh = MeshFor(filter.sharedMesh, style);
            if (mesh == null) return false;

            var go = new GameObject(name);
            go.transform.SetParent(head, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            var source = headRenderer.sharedMaterial;
            renderer.sharedMaterials = new[] { Paint(source, primary), Paint(source, secondary) };
            return true;
        }

        static Material Paint(Material source, Color colour)
        {
            if (s_Materials.TryGetValue((source, colour), out var cached) && cached != null) return cached;
            var material = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.name = "Gorro";
            foreach (var p in new[] { "_MainTex", "_BaseMap" })
            {
                if (material.HasProperty(p)) material.SetTexture(p, Texture2D.whiteTexture);
            }

            foreach (var p in new[] { "_Color", "_BaseColor" })
            {
                if (material.HasProperty(p)) material.SetColor(p, colour);
            }

            // El borde de todos los jugadores (crema, ver ClientBarraTint): el tinte no pasa por
            // el gorro y si no quedaria el de fabrica de la cabeza.
            if (material.HasProperty("_RimColor")) material.SetColor("_RimColor", new Color(0.957f, 0.914f, 0.824f));
            s_Materials[(source, colour)] = material;
            return material;
        }

        // ── Armado ────────────────────────────────────────────────────────────────────────────

        static Mesh MeshFor(Mesh head, Style style)
        {
            var key = (head.GetInstanceID(), style);
            if (s_Meshes.TryGetValue(key, out var cached) && cached != null) return cached;
            if (!head.isReadable)
            {
                Debug.LogWarning($"[Gorros] La cabeza {head.name} no es legible: sin gorro.");
                return null;
            }

            var shape = new Shape(head.vertices, head.triangles);
            var b = new Builder();
            switch (style)
            {
                case Style.Piluso:
                    shape.Dome(b, 0, front: 0.70f, back: 0.62f, thickness: 0.065f);
                    shape.Band(b, 1, 0.70f, 0.77f, 0.075f);
                    shape.Brim(b, 0, 0.69f, 0.06f, 0.22f, arc: 0f, droop: 0.10f);
                    break;
                case Style.Gorra:
                    shape.Dome(b, 0, front: 0.72f, back: 0.62f, thickness: 0.055f);
                    shape.Brim(b, 1, 0.71f, 0.05f, 0.42f, arc: 150f * Mathf.Deg2Rad, droop: 0.05f);
                    break;
                case Style.Vincha:
                    shape.Band(b, 1, 0.70f, 0.79f, 0.045f);
                    break;
                case Style.Lana:
                    shape.Dome(b, 0, front: 0.64f, back: 0.50f, thickness: 0.085f);
                    shape.Band(b, 1, 0.62f, 0.74f, 0.115f);
                    shape.Pompom(b, 1, 0.14f);
                    break;
            }

            var mesh = b.ToMesh("Gorro_" + style);
            s_Meshes[key] = mesh;
            return mesh;
        }

        /// <summary>La cabeza como blanco de rayos, y las piezas que se arman sobre ella.</summary>
        class Shape
        {
            readonly Vector3[] m_V;
            readonly int[] m_T;
            readonly Vector3 m_Low, m_High, m_Centre;
            readonly float m_Height;

            public Shape(Vector3[] vertices, int[] triangles)
            {
                m_V = vertices;
                m_T = triangles;
                m_Low = m_High = vertices[0];
                var sum = Vector3.zero;
                foreach (var v in vertices)
                {
                    m_Low = Vector3.Min(m_Low, v);
                    m_High = Vector3.Max(m_High, v);
                    sum += v;
                }

                m_Height = Mathf.Max(0.01f, m_High.y - m_Low.y);
                // En x y z, el promedio de los vertices: la caja se va para atras con el rodete.
                var mean = sum / vertices.Length;
                m_Centre = new Vector3(mean.x, m_Low.y + m_Height * 0.55f, mean.z);
            }

            float Y(float fraction) => m_Low.y + m_Height * fraction;

            /// <summary>Distancia desde <paramref name="origin"/> a la capa mas externa de la cabeza.</summary>
            float Cast(Vector3 origin, Vector3 dir, float fallback)
            {
                float best = -1f;
                for (int i = 0; i + 2 < m_T.Length; i += 3)
                {
                    var a = m_V[m_T[i]];
                    var e1 = m_V[m_T[i + 1]] - a;
                    var e2 = m_V[m_T[i + 2]] - a;
                    var p = Vector3.Cross(dir, e2);
                    float det = Vector3.Dot(e1, p);
                    if (Mathf.Abs(det) < 1e-9f) continue;
                    float inv = 1f / det;
                    var s = origin - a;
                    float u = Vector3.Dot(s, p) * inv;
                    if (u < 0f || u > 1f) continue;
                    var q = Vector3.Cross(s, e1);
                    float v = Vector3.Dot(dir, q) * inv;
                    if (v < 0f || u + v > 1f) continue;
                    float t = Vector3.Dot(e2, q) * inv;
                    if (t > best) best = t;
                }

                return best > 0f ? best : fallback;
            }

            /// <summary>La direccion de un rayo del casquete: <paramref name="j"/> alrededor, <paramref name="s"/> de abajo (0) al tope (1).</summary>
            Vector3 DomeDir(float j, float s, float front, float back)
            {
                float th = j / k_Segments * Mathf.PI * 2f;
                float behind = (1f - Mathf.Cos(th)) * 0.5f;
                float cut = Y(Mathf.Lerp(front, back, behind));
                var flat = new Vector3(Mathf.Sin(th), 0f, Mathf.Cos(th));
                float e0 = Mathf.Atan2(cut - m_Centre.y, m_Height * 0.5f);
                float e = Mathf.Lerp(e0, 88f * Mathf.Deg2Rad, s);
                return (flat * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e)).normalized;
            }

            /// <summary>Casquete: corta a la altura <paramref name="front"/> en la frente y <paramref name="back"/> en la nuca.</summary>
            public void Dome(Builder b, int sub, float front, float back, float thickness)
            {
                int start = b.Count;
                float last = m_Height * 0.5f;
                for (int k = 0; k <= k_Rings; k++)
                {
                    float s = k / (float)k_Rings;
                    for (int j = 0; j < k_Segments; j++)
                    {
                        var dir = DomeDir(j, s, front, back);
                        // Lo mas afuera entre este rayo y los de alrededor (medio paso para cada
                        // lado): un bulto de pelo que cae entre dos rayos ya no atraviesa la cara
                        // del gorro, que era lo que hacia que se viera "metido" en la cabeza.
                        float far = Cast(m_Centre, dir, last);
                        for (int dj = -1; dj <= 1; dj++)
                        for (int dk = -1; dk <= 1; dk++)
                        {
                            if (dj == 0 && dk == 0) continue;
                            float ss = Mathf.Clamp01(s + dk * 0.5f / k_Rings);
                            far = Mathf.Max(far, Cast(m_Centre, DomeDir(j + dj * 0.5f, ss, front, back), far));
                        }

                        last = far;
                        b.Add(m_Centre + dir * (last + thickness * m_Height));
                    }
                }

                for (int k = 0; k < k_Rings; k++)
                for (int j = 0; j < k_Segments; j++)
                {
                    int a = start + k * k_Segments + j, c = start + k * k_Segments + (j + 1) % k_Segments;
                    b.Quad(sub, a, c, a + k_Segments, c + k_Segments, m_Centre);
                }

                // La tapa de arriba, cerrando el ultimo anillo.
                float top = Cast(m_Centre, Vector3.up, m_Height * 0.5f);
                int pole = b.Add(m_Centre + Vector3.up * (top + thickness * m_Height));
                int ring = start + k_Rings * k_Segments;
                for (int j = 0; j < k_Segments; j++)
                {
                    b.Tri(sub, ring + j, ring + (j + 1) % k_Segments, pole, m_Centre);
                }
            }

            /// <summary>Una franja horizontal ajustada a la cabeza entre dos alturas (vincha, doblez del gorro).</summary>
            public void Band(Builder b, int sub, float from, float to, float thickness)
            {
                int start = b.Count;
                foreach (float y in new[] { from, to })
                {
                    var origin = new Vector3(m_Centre.x, Y(y), m_Centre.z);
                    for (int j = 0; j < k_Segments; j++)
                    {
                        float th = j / (float)k_Segments * Mathf.PI * 2f;
                        var dir = new Vector3(Mathf.Sin(th), 0f, Mathf.Cos(th));
                        // Igual que el casquete: lo mas afuera entre este rayo y los vecinos,
                        // y tambien un poco mas arriba y mas abajo (la franja tiene alto).
                        float far = Cast(origin, dir, m_Height * 0.5f);
                        foreach (float dth in new[] { -0.5f, 0.5f })
                        {
                            float a2 = (j + dth) / k_Segments * Mathf.PI * 2f;
                            far = Mathf.Max(far, Cast(origin, new Vector3(Mathf.Sin(a2), 0f, Mathf.Cos(a2)), far));
                        }

                        foreach (float dy in new[] { -0.03f, 0.03f })
                        {
                            far = Mathf.Max(far, Cast(origin + Vector3.up * (dy * m_Height), dir, far));
                        }

                        b.Add(origin + dir * (far + thickness * m_Height));
                    }
                }

                var middle = new Vector3(m_Centre.x, Y((from + to) * 0.5f), m_Centre.z);
                for (int j = 0; j < k_Segments; j++)
                {
                    int a = start + j, c = start + (j + 1) % k_Segments;
                    b.Quad(sub, a, c, a + k_Segments, c + k_Segments, middle);
                }
            }

            /// <summary>
            /// Un ala: todo alrededor (<paramref name="arc"/> 0, piluso) o una visera de frente
            /// del ancho de <paramref name="arc"/> radianes.
            /// </summary>
            public void Brim(Builder b, int sub, float y, float inner, float outer, float arc, float droop)
            {
                bool round = arc <= 0f;
                int count = round ? k_Segments : k_Segments / 2 + 1;
                var origin = new Vector3(m_Centre.x, Y(y), m_Centre.z);
                var rim = new List<(Vector3 inside, Vector3 outside)>(count);
                for (int j = 0; j < count; j++)
                {
                    float th = round ? j / (float)count * Mathf.PI * 2f : Mathf.Lerp(-arc * 0.5f, arc * 0.5f, j / (float)(count - 1));
                    var dir = new Vector3(Mathf.Sin(th), 0f, Mathf.Cos(th));
                    float at = Cast(origin, dir, m_Height * 0.5f) + inner;
                    // La visera es mas larga en el medio y se afina hacia los costados.
                    float reach = round ? outer : outer * Mathf.Max(0.25f, Mathf.Cos(th * 0.9f));
                    rim.Add((origin + dir * at, origin + dir * (at + reach) - Vector3.up * droop));
                }

                int last = round ? count : count - 1;
                for (int j = 0; j < last; j++)
                {
                    var p = rim[j];
                    var q = rim[(j + 1) % count];
                    b.TwoSidedQuad(sub, p.inside, p.outside, q.inside, q.outside);
                }
            }

            /// <summary>El pompon, arriba de todo.</summary>
            public void Pompom(Builder b, int sub, float radius)
            {
                float top = Cast(m_Centre, Vector3.up, m_Height * 0.5f);
                var centre = m_Centre + Vector3.up * (top + radius * 0.85f);
                const int n = 10;
                int start = b.Count;
                for (int k = 0; k <= n; k++)
                {
                    float ph = Mathf.PI * k / n;
                    for (int j = 0; j < n; j++)
                    {
                        float th = Mathf.PI * 2f * j / n;
                        b.Add(centre + radius * new Vector3(Mathf.Sin(ph) * Mathf.Cos(th), Mathf.Cos(ph), Mathf.Sin(ph) * Mathf.Sin(th)));
                    }
                }

                for (int k = 0; k < n; k++)
                for (int j = 0; j < n; j++)
                {
                    int a = start + k * n + j, c = start + k * n + (j + 1) % n;
                    b.Quad(sub, a, c, a + n, c + n, centre);
                }
            }
        }

        /// <summary>
        /// Junta vertices y triangulos en dos submallas (color principal y secundario). Cada
        /// triangulo se orienta solo para mirar hacia afuera de un punto de adentro: asi no hay
        /// que acertar el sentido de cada cara a mano.
        /// </summary>
        class Builder
        {
            readonly List<Vector3> m_Vertices = new List<Vector3>();
            readonly List<int>[] m_Sub = { new List<int>(), new List<int>() };

            public int Count => m_Vertices.Count;

            public int Add(Vector3 v)
            {
                m_Vertices.Add(v);
                return m_Vertices.Count - 1;
            }

            public void Tri(int sub, int a, int b, int c, Vector3 inside)
            {
                var pa = m_Vertices[a];
                var normal = Vector3.Cross(m_Vertices[b] - pa, m_Vertices[c] - pa);
                var centroid = (pa + m_Vertices[b] + m_Vertices[c]) / 3f;
                // Unity: frente en sentido horario, normal = Cross(b-a, c-a) apunta al frente.
                if (Vector3.Dot(normal, centroid - inside) < 0f) (b, c) = (c, b);
                m_Sub[sub].Add(a);
                m_Sub[sub].Add(b);
                m_Sub[sub].Add(c);
            }

            /// <summary>a-c abajo, b-d arriba (o adentro y afuera).</summary>
            public void Quad(int sub, int a, int c, int b, int d, Vector3 inside)
            {
                Tri(sub, a, b, c, inside);
                Tri(sub, c, b, d, inside);
            }

            /// <summary>Un cuadrilatero visible de los dos lados (las alas), con vertices propios por cara.</summary>
            public void TwoSidedQuad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                for (int face = 0; face < 2; face++)
                {
                    int ia = Add(a), ib = Add(b), ic = Add(c), id = Add(d);
                    var up = face == 0 ? Vector3.up : Vector3.down;
                    var inside = (a + b + c + d) * 0.25f - up;
                    Tri(sub, ia, ib, ic, inside);
                    Tri(sub, ic, ib, id, inside);
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
                mesh.SetVertices(m_Vertices);
                mesh.subMeshCount = 2;
                mesh.SetTriangles(m_Sub[0], 0);
                mesh.SetTriangles(m_Sub[1], 1);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
