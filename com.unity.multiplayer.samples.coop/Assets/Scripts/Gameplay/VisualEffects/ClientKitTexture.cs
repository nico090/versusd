using System.Collections.Generic;
using UnityEngine;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>Las zonas de la ropa de futbolista, en el orden de la paleta de <see cref="ClientKitTexture"/>.</summary>
    public enum KitZone : byte
    {
        Camiseta,
        Manga,
        Short,
        Media,
        Botin,
        Piel,
        Pelo,
        Faldon,
        /// <summary>La rodilla al aire. Aparte de la piel de la cara para que un pantalon largo la tape.</summary>
        Rodilla,
    }

    /// <summary>
    /// Que zona de la ropa le toca a un punto del cuerpo. Funcion pura: se prueba sin Unity.
    /// </summary>
    /// <remarks>
    /// <para>En estos modelos el torso trae piernas, botines y hombreras, pero no brazos (las
    /// manos son mallas aparte) y los hombros estan pesados a la columna: por eso casi todo se
    /// decide por posicion y no por hueso. Solo los huesos de pie, mano y cabeza mandan.</para>
    ///
    /// <para>Las medidas salen de mirar las cuatro mallas renderizadas con la textura generada
    /// (un lector del FBX en Python, fuera de Unity): camiseta hasta la cintura, hombros del
    /// secundario, short hasta arriba de la rodilla, rodilla al aire, medias y botines.</para>
    /// </remarks>
    public static class KitZones
    {
        /// <summary>Sin zona por hueso: la decide la posicion.</summary>
        public const int ByPosition = -1;

        /// <summary>La zona que impone el hueso dominante, o <see cref="ByPosition"/>.</summary>
        public static int FromBone(string bone)
        {
            string n = bone ?? string.Empty;
            if (n.Contains("Foot") || n.Contains("Toe")) return (int)KitZone.Botin;
            if (n.Contains("ForeArm") || n.Contains("Hand") || n.Contains("Head") || n.Contains("Neck")) return (int)KitZone.Piel;
            if (n.Contains("Cloak")) return (int)KitZone.Faldon;
            return ByPosition;
        }

        /// <param name="boneZone">Lo que dio <see cref="FromBone"/> para el triangulo.</param>
        /// <param name="height">Altura del punto, 0 en la suela y 1 arriba de la malla.</param>
        /// <param name="hips">Altura del hueso de la cadera en la misma escala.</param>
        /// <param name="lateral">Distancia al eje del cuerpo, en unidades del hombro (1 = el hueso del brazo).</param>
        public static KitZone For(int boneZone, float height, float hips, float lateral)
        {
            if (boneZone != ByPosition) return (KitZone)boneZone;

            if (height > hips + 0.03f)
            {
                // Los hombros (lo que queda mas afuera que el brazo) y el cuello, del secundario.
                if (lateral > 1.2f || height > 0.975f) return KitZone.Manga;
                return KitZone.Camiseta;
            }

            if (height > hips * 0.72f) return KitZone.Short;
            if (height > hips * 0.6f) return KitZone.Rodilla;
            if (height < 0.05f) return KitZone.Botin;
            return KitZone.Media;
        }
    }

    /// <summary>
    /// Pinta una camiseta de verdad sobre el cuerpo del modelo: una textura nueva, dibujada en el
    /// espacio UV de la malla, con cada zona de un color liso (camiseta, mangas, short, medias,
    /// botines, piel). Reemplaza la textura de fabrica, que era una armadura de fantasia con
    /// circuitos, y a la que un tinte no la convertia en ropa.
    /// </summary>
    /// <remarks>
    /// <para>La zona sale de los pesos de hueso de cada vertice (ver <see cref="KitZones"/>), asi
    /// que no depende de como esta armado el atlas de cada modelo. Cada triangulo se rellena en
    /// UV con la zona de la mayoria de sus vertices, y despues se ensancha el dibujo unos pixeles
    /// para que el filtrado no traiga negro de las costuras.</para>
    ///
    /// <para>Necesita leer la malla (Read/Write en el import de CharacterSet.fbx). Si no puede,
    /// devuelve null y el que llama cae a un color liso.</para>
    ///
    /// <para>La mascara de zonas se calcula una vez por malla y la textura una vez por malla y
    /// paleta: con ocho barras y cuatro pieles son pocas y chicas.</para>
    /// </remarks>
    public static class ClientKitTexture
    {
        const int k_Size = 256;
        const byte k_Empty = 255;

        static readonly Dictionary<Mesh, byte[]> s_Masks = new Dictionary<Mesh, byte[]>();
        static readonly Dictionary<string, Texture2D> s_Textures = new Dictionary<string, Texture2D>();
        static readonly HashSet<Mesh> s_Unreadable = new HashSet<Mesh>();

        /// <summary>
        /// La textura de la ropa para este cuerpo con esta paleta (un color por <see cref="KitZone"/>).
        /// <paramref name="key"/> identifica la paleta para el cache.
        /// </summary>
        public static Texture2D For(SkinnedMeshRenderer body, Color[] palette, string key)
        {
            var mesh = body != null ? body.sharedMesh : null;
            if (mesh == null || s_Unreadable.Contains(mesh)) return null;

            string cacheKey = mesh.GetInstanceID() + "|" + key;
            if (s_Textures.TryGetValue(cacheKey, out var cached) && cached != null) return cached;

            var mask = MaskFor(body, mesh);
            if (mask == null) return null;

            var pixels = new Color32[k_Size * k_Size];
            for (int i = 0; i < pixels.Length; i++)
            {
                int zone = mask[i] == k_Empty ? (int)KitZone.Camiseta : mask[i];
                Color c = palette[Mathf.Min(zone, palette.Length - 1)];
                // Un grano apenas, para que el liso no se vea de plastico.
                float grain = 1f + (Hash(i) - 0.5f) * 0.05f;
                pixels[i] = new Color(c.r * grain, c.g * grain, c.b * grain, 1f);
            }

            var texture = new Texture2D(k_Size, k_Size, TextureFormat.RGBA32, true)
            {
                name = "Kit " + key,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            s_Textures[cacheKey] = texture;
            return texture;
        }

        static float Hash(int i)
        {
            unchecked
            {
                uint h = (uint)i * 2654435761u;
                h ^= h >> 15;
                h *= 2246822519u;
                h ^= h >> 13;
                return (h & 0xFFFF) / 65535f;
            }
        }

        static byte[] MaskFor(SkinnedMeshRenderer body, Mesh mesh)
        {
            if (s_Masks.TryGetValue(mesh, out var known)) return known;

            if (!mesh.isReadable)
            {
                s_Unreadable.Add(mesh);
                Debug.LogWarning($"[Kit] La malla {mesh.name} no se puede leer: activar Read/Write en su import para pintar la camiseta.");
                return null;
            }

            var uv = mesh.uv;
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            var bindposes = mesh.bindposes;
            var bones = body.bones;
            var triangles = mesh.triangles;
            if (uv.Length != vertices.Length || weights.Length != vertices.Length || bones.Length == 0)
            {
                s_Unreadable.Add(mesh);
                return null;
            }

            // Arriba y abajo del cuerpo en el espacio de la malla, desde las poses de bind: el
            // FBX puede venir con Z para arriba, asi que no se asume Y.
            Vector3 head = BonePosition("Head", bones, bindposes, out bool hasHead);
            Vector3 foot = BonePosition("Foot", bones, bindposes, out bool hasFoot);
            Vector3 hipsAt = BonePosition("Hips", bones, bindposes, out bool hasHips);
            Vector3 up;
            float floor, span;
            if (hasHead && hasFoot && (head - foot).sqrMagnitude > 1e-6f)
            {
                up = (head - foot).normalized;
                floor = Vector3.Dot(foot, up);
                span = Vector3.Dot(head, up) - floor;
            }
            else
            {
                up = Vector3.up;
                var b = mesh.bounds;
                floor = b.min.y;
                span = Mathf.Max(0.01f, b.size.y);
            }

            // El pie del rig esta en el tobillo, no en la suela: se baja el piso a la del modelo.
            float lowest = float.MaxValue;
            foreach (var v in vertices) lowest = Mathf.Min(lowest, Vector3.Dot(v, up));
            float top = floor + span;
            floor = Mathf.Min(floor, lowest);
            span = Mathf.Max(0.01f, top - floor);
            float hips = hasHips ? (Vector3.Dot(hipsAt, up) - floor) / span : 0.5f;

            // El eje del cuerpo y el ancho de hombro, de los huesos de columna y brazo.
            Vector3 spineAt = BonePosition("Spine", bones, bindposes, out bool hasSpine);
            Vector3 armAt = BonePosition("LeftArm", bones, bindposes, out bool hasArm);
            var side = Vector3.Cross(up, Vector3.forward);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();
            float centre = hasSpine ? Vector3.Dot(spineAt, side) : Vector3.Dot(mesh.bounds.center, side);
            float shoulder = hasArm && hasSpine ? Mathf.Abs(Vector3.Dot(armAt - spineAt, side)) : 0f;
            if (shoulder < 1e-4f) shoulder = Mathf.Max(0.01f, mesh.bounds.extents.x * 0.45f);

            var boneZones = new int[vertices.Length];
            var heights = new float[vertices.Length];
            var laterals = new float[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var w = weights[i];
                int index = w.boneIndex0;
                float best = w.weight0;
                if (w.weight1 > best) { best = w.weight1; index = w.boneIndex1; }
                if (w.weight2 > best) { best = w.weight2; index = w.boneIndex2; }
                if (w.weight3 > best) { index = w.boneIndex3; }

                string bone = index >= 0 && index < bones.Length && bones[index] != null ? bones[index].name : null;
                boneZones[i] = KitZones.FromBone(bone);
                heights[i] = (Vector3.Dot(vertices[i], up) - floor) / span;
                laterals[i] = Mathf.Abs(Vector3.Dot(vertices[i], side) - centre) / shoulder;
            }

            var mask = new byte[k_Size * k_Size];
            for (int i = 0; i < mask.Length; i++) mask[i] = k_Empty;

            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                int boneZone = Majority(boneZones[a], boneZones[b], boneZones[c]);
                Fill(mask, uv[a] * k_Size, uv[b] * k_Size, uv[c] * k_Size,
                    new Vector3(heights[a], heights[b], heights[c]),
                    new Vector3(laterals[a], laterals[b], laterals[c]), boneZone, hips);
            }

            // Ensanchar el dibujo hacia los pixeles vacios: el mip y el bilineal leen afuera del
            // triangulo, y sin esto las costuras salen negras.
            for (int pass = 0; pass < 4; pass++) Dilate(mask);

            s_Masks[mesh] = mask;
            return mask;
        }

        static Vector3 BonePosition(string part, Transform[] bones, Matrix4x4[] bindposes, out bool found)
        {
            for (int i = 0; i < bones.Length && i < bindposes.Length; i++)
            {
                if (bones[i] == null) continue;
                string n = bones[i].name;
                if (!n.Contains(part) || n.Contains("Up")) continue;
                found = true;
                return bindposes[i].inverse.MultiplyPoint3x4(Vector3.zero);
            }

            found = false;
            return Vector3.zero;
        }

        static int Majority(int a, int b, int c)
        {
            if (a == b || a == c) return a;
            if (b == c) return b;
            // Los tres distintos: que decida la posicion.
            return KitZones.ByPosition;
        }

        /// <summary>
        /// Rellena un triangulo en UV. La zona se decide por pixel, con la altura y la distancia
        /// al eje interpoladas: asi cintura, cuello y hombros salen con corte limpio y no con el
        /// serrucho de los triangulos de una malla de pocos poligonos.
        /// </summary>
        static void Fill(byte[] mask, Vector2 a, Vector2 b, Vector2 c, Vector3 height, Vector3 lateral, int boneZone, float hips)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
            int maxX = Mathf.Min(k_Size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
            int maxY = Mathf.Min(k_Size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));

            float area = Edge(a, b, c);
            if (Mathf.Abs(area) < 1e-6f)
            {
                // Triangulo degenerado en UV: al menos sus esquinas.
                var zone = (byte)KitZones.For(boneZone, height.x, hips, lateral.x);
                Plot(mask, a, zone);
                Plot(mask, b, zone);
                Plot(mask, c, zone);
                return;
            }

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float w0 = Edge(b, c, p) / area;
                    float w1 = Edge(c, a, p) / area;
                    float w2 = 1f - w0 - w1;
                    // Un poco de margen: los triangulos finitos no se pierden entre pixeles.
                    if (w0 < -0.02f || w1 < -0.02f || w2 < -0.02f) continue;
                    float h = w0 * height.x + w1 * height.y + w2 * height.z;
                    float l = w0 * lateral.x + w1 * lateral.y + w2 * lateral.z;
                    mask[y * k_Size + x] = (byte)KitZones.For(boneZone, h, hips, l);
                }
            }
        }

        static void Plot(byte[] mask, Vector2 p, byte zone)
        {
            int x = Mathf.Clamp((int)p.x, 0, k_Size - 1);
            int y = Mathf.Clamp((int)p.y, 0, k_Size - 1);
            mask[y * k_Size + x] = zone;
        }

        static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        static void Dilate(byte[] mask)
        {
            var copy = (byte[])mask.Clone();
            for (int y = 0; y < k_Size; y++)
            {
                for (int x = 0; x < k_Size; x++)
                {
                    int i = y * k_Size + x;
                    if (copy[i] != k_Empty) continue;
                    if (x > 0 && copy[i - 1] != k_Empty) mask[i] = copy[i - 1];
                    else if (x < k_Size - 1 && copy[i + 1] != k_Empty) mask[i] = copy[i + 1];
                    else if (y > 0 && copy[i - k_Size] != k_Empty) mask[i] = copy[i - k_Size];
                    else if (y < k_Size - 1 && copy[i + k_Size] != k_Empty) mask[i] = copy[i + k_Size];
                }
            }
        }
    }
}
