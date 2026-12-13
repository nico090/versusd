using System.Collections.Generic;
using UnityEngine;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Las superficies de los escenarios, armadas en codigo: cesped cortado a franjas, tierra de
    /// potrero con piedritas y matas, adoquin, ladrillo con hollin, chapa con oxido, tablones,
    /// asfalto y hormigon. Cada una a 256 px, con ruido que repite sin costuras, y con su mapa de
    /// normales sacado del brillo (lo oscuro queda hundido: la junta, la sisa, el surco).
    /// </summary>
    /// <remarks>
    /// Sin PNG importados a proposito: no hay asset que pueda pisar un pase de Editor ni que haya
    /// que reimportar, y se ve igual en el servidor (que no las arma) y en todos los clientes.
    /// </remarks>
    public static partial class ClientArenaVisuals
    {
        const int TexSize = 256;
        const float S = TexSize;

        static readonly Dictionary<Texture2D, Texture2D> s_Normals = new Dictionary<Texture2D, Texture2D>();

        // ── Ruido que repite ──────────────────────────────────────────────────────────────────

        static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 73856093 ^ y * 19349663 ^ seed * 83492791);
            h ^= h >> 13;
            h *= 0x5bd1e995;
            h ^= h >> 15;
            return (h & 0xFFFF) / 65535f;
        }

        static int Wrap(int v, int period) => ((v % period) + period) % period;

        /// <summary>Ruido de valor suave, periodico cada <paramref name="period"/> celdas.</summary>
        static float ValueNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(Wrap(x0, period), Wrap(y0, period), seed);
            float b = Hash(Wrap(x0 + 1, period), Wrap(y0, period), seed);
            float c = Hash(Wrap(x0, period), Wrap(y0 + 1, period), seed);
            float d = Hash(Wrap(x0 + 1, period), Wrap(y0 + 1, period), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Como <see cref="Fbm"/> pero con otra frecuencia en cada eje (chorreados, vetas).</summary>
        static float FbmXY(float u, float v, int fx, int fy, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                int px = fx << i, py = fy << i;
                float x = u * px, y = v * py;
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float tx = x - x0, ty = y - y0;
                tx = tx * tx * (3f - 2f * tx);
                ty = ty * ty * (3f - 2f * ty);
                int sd = seed + i * 31;
                float a = Hash(Wrap(x0, px), Wrap(y0, py), sd), b = Hash(Wrap(x0 + 1, px), Wrap(y0, py), sd);
                float c = Hash(Wrap(x0, px), Wrap(y0 + 1, py), sd), d = Hash(Wrap(x0 + 1, px), Wrap(y0 + 1, py), sd);
                sum += Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty) * amp;
                norm += amp;
                amp *= 0.5f;
            }

            return sum / norm;
        }

        /// <summary>Ruido fractal en [0,1] sobre el tile entero (u, v en [0,1)), sin costura.</summary>
        static float Fbm(float u, float v, int frequency, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int f = frequency;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise(u * f, v * f, f, seed + i * 31) * amp;
                norm += amp;
                amp *= 0.5f;
                f *= 2;
            }

            return sum / norm;
        }

        static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        // ── Cesped ────────────────────────────────────────────────────────────────────────────

        static Color GrassStripes(int x, int y)
        {
            float u = x / S, v = y / S;
            bool light = x < TexSize / 2;
            var baseColor = light ? new Color(0.31f, 0.62f, 0.25f) : new Color(0.23f, 0.51f, 0.20f);
            // Manchones de pasto mas tupido y mas seco, y hoja por hoja.
            float patch = Fbm(u, v, 4, 4, 11);
            float blade = Hash(x, y / 3, 12);
            var c = Color.Lerp(Shade(baseColor, 0.86f), Shade(baseColor, 1.12f), patch);
            c = Color.Lerp(c, new Color(0.55f, 0.58f, 0.28f), Mathf.Clamp01((Fbm(u, v, 8, 3, 13) - 0.68f) * 2.5f));
            return Shade(c, 0.88f + blade * 0.22f);
        }

        static Color GrassStripesZ(int x, int y) => GrassStripes(y, x);

        // ── Tierra del potrero ────────────────────────────────────────────────────────────────

        static Color Dirt(int x, int y)
        {
            float u = x / S, v = y / S;
            float n = Fbm(u, v, 4, 5, 21);
            var dirt = Color.Lerp(new Color(0.42f, 0.30f, 0.19f), new Color(0.62f, 0.47f, 0.31f), n);

            // Huellas y charcos secos: zonas mas oscuras y lisas.
            float wet = Mathf.Clamp01((Fbm(u, v, 3, 3, 22) - 0.62f) * 4f);
            dirt = Color.Lerp(dirt, new Color(0.30f, 0.22f, 0.15f), wet * 0.6f);

            // Piedritas: una por celda de 16 px, en un lugar al azar.
            int cx = x / 16, cy = y / 16;
            float px = (cx + 0.2f + Hash(cx, cy, 23) * 0.6f) * 16f, py = (cy + 0.2f + Hash(cx, cy, 24) * 0.6f) * 16f;
            float radius = 1.5f + Hash(cx, cy, 25) * 3f;
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(px, py));
            if (Hash(cx, cy, 26) > 0.72f && d < radius)
            {
                float k = 0.75f + Hash(cx, cy, 27) * 0.5f;
                var pebble = Color.Lerp(dirt, new Color(0.60f, 0.57f, 0.52f), 0.7f);
                dirt = Color.Lerp(Shade(pebble, k), Shade(pebble, k * 0.75f), d / radius);
            }

            // Matas de pasto pelado.
            float tuft = Fbm(u, v, 6, 3, 28);
            if (tuft > 0.66f)
            {
                dirt = Color.Lerp(dirt, Shade(new Color(0.36f, 0.50f, 0.20f), 0.8f + Hash(x, y, 29) * 0.4f),
                    Mathf.Clamp01((tuft - 0.66f) * 6f));
            }

            return Shade(dirt, 0.94f + Hash(x, y, 30) * 0.12f);
        }

        // ── Adoquin del puerto ────────────────────────────────────────────────────────────────

        static Color Cobbles(int x, int y)
        {
            const int h = 32, w = 32;
            int row = y / h;
            int sx = x + (row % 2) * (w / 2);
            int col = sx / w;
            float lx = (sx % w) / (float)w, ly = (y % h) / (float)h;
            // Distancia al borde de la piedra, deformada un poco para que no sean cuadrados.
            float edge = Mathf.Min(Mathf.Min(lx, 1f - lx), Mathf.Min(ly, 1f - ly));
            edge += (Fbm(x / S, y / S, 16, 2, 31) - 0.5f) * 0.08f;

            var grout = new Color(0.16f, 0.16f, 0.15f);
            float moss = Fbm(x / S, y / S, 8, 3, 32);
            grout = Color.Lerp(grout, new Color(0.18f, 0.26f, 0.14f), Mathf.Clamp01((moss - 0.55f) * 3f));
            if (edge < 0.05f) return grout;

            float tone = Hash(Wrap(col, TexSize / w), row, 33);
            var stone = Color.Lerp(new Color(0.32f, 0.32f, 0.34f), new Color(0.52f, 0.50f, 0.47f), tone);
            // Abombada: mas clara en el medio, gastada en el borde.
            float dome = Mathf.Clamp01(edge / 0.25f);
            stone = Shade(stone, 0.72f + dome * 0.32f);
            return Shade(stone, 0.92f + Fbm(x / S, y / S, 32, 2, 34) * 0.16f);
        }

        // ── Ladrillo ──────────────────────────────────────────────────────────────────────────

        static Color Bricks(int x, int y)
        {
            const int h = 32, w = 64, mortar = 4;
            int row = y / h;
            int sx = x + (row % 2) * (w / 2);
            int col = sx / w;
            int mx = sx % w, my = y % h;

            var mortarColor = new Color(0.74f, 0.70f, 0.62f) * (0.9f + Hash(x, y, 41) * 0.1f);
            // Ladrillos despuntados: el borde de la junta come un poco segun el ruido.
            float chip = Fbm(x / S, y / S, 32, 2, 42) * 3f;
            if (mx < mortar + chip * 0.5f || my < mortar + chip * 0.3f) return Shade(mortarColor, 1f);

            float tone = Hash(Wrap(col, TexSize / w), row, 43);
            var brick = Color.Lerp(new Color(0.55f, 0.22f, 0.15f), new Color(0.76f, 0.39f, 0.25f), tone);
            // Algunos ladrillos mas quemados, y el hollin del barrio por encima.
            if (Hash(Wrap(col, TexSize / w), row, 44) > 0.85f) brick = Shade(brick, 0.7f);
            float soot = Fbm(x / S, y / S, 3, 4, 45);
            brick = Color.Lerp(brick, new Color(0.18f, 0.14f, 0.12f), Mathf.Clamp01((soot - 0.55f) * 1.6f));
            // El canto del ladrillo, mas oscuro: le da volumen junto con las normales.
            float rim = Mathf.Clamp01(Mathf.Min(mx - mortar, my - mortar) / 4f);
            return Shade(brick, (0.8f + rim * 0.2f) * (0.92f + Hash(x, y, 46) * 0.12f));
        }

        // ── Chapa acanalada ───────────────────────────────────────────────────────────────────

        static Color Corrugated(int x, int y)
        {
            float u = x / S, v = y / S;
            // Cuatro ondas por tile, con un brillo duro en la cresta.
            float phase = u * Mathf.PI * 2f * 4f;
            float wave = 0.72f + 0.28f * Mathf.Sin(phase);
            float crest = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(phase + 0.6f)), 12f) * 0.25f;
            var c = new Color(wave + crest, wave + crest, wave + crest);

            // Chorreados de oxido: ruido estirado hacia abajo.
            float rust = FbmXY(u, v, 8, 2, 4, 51);
            float streak = Mathf.Clamp01((rust - 0.58f) * 3f);
            c = Color.Lerp(c, new Color(0.55f, 0.30f, 0.15f) * wave, streak * 0.75f);
            // Pintura saltada en manchas chicas.
            if (Fbm(u, v, 16, 2, 52) > 0.8f) c = Shade(c, 0.75f);
            return Shade(c, 0.95f + Hash(x, y, 53) * 0.08f);
        }

        // ── Tablones ──────────────────────────────────────────────────────────────────────────

        static Color Planks(int x, int y)
        {
            const int boardH = 64;
            int board = y / boardH;
            int offset = (int)(Hash(board, 0, 61) * TexSize);
            int bx = Wrap(x + offset, TexSize);
            bool seam = y % boardH < 3 || bx < 3;
            if (seam) return new Color(0.22f, 0.20f, 0.18f);

            float u = bx / S, v = y / S;
            float grainWarp = FbmXY(u, v, 4, 16, 3, 62) * 18f;
            float grain = 0.82f + 0.18f * Mathf.Sin((y + grainWarp) * 0.9f);
            float tone = 0.8f + Hash(board, 1, 63) * 0.25f;
            var c = Color.white * (tone * grain);
            // Clavos en las puntas de cada tablon.
            int ny = board * boardH + boardH / 2;
            if ((bx - 10) * (bx - 10) + (y - ny) * (y - ny) < 6) return new Color(0.25f, 0.25f, 0.27f);
            c.a = 1f;
            return Shade(c, 0.92f + Fbm(u, v, 16, 2, 64) * 0.14f);
        }

        // ── Asfalto y hormigon ────────────────────────────────────────────────────────────────

        static Color Asphalt(int x, int y)
        {
            float u = x / S, v = y / S;
            float n = 0.78f + Fbm(u, v, 8, 4, 71) * 0.25f;
            // Piedra partida del asfalto: puntitos claros.
            if (Hash(x, y, 72) > 0.94f) n += 0.18f;
            // Grietas: la linea donde el ruido cruza el medio.
            float crack = Mathf.Abs(Fbm(u, v, 4, 4, 73) - 0.5f);
            if (crack < 0.004f) n *= 0.7f;
            // Manchas de aceite.
            n *= 1f - Mathf.Clamp01((Fbm(u, v, 4, 3, 74) - 0.7f) * 3f) * 0.35f;
            return new Color(n, n, n);
        }

        static Color Concrete(int x, int y)
        {
            float u = x / S, v = y / S;
            float n = 0.82f + Fbm(u, v, 4, 5, 81) * 0.2f;
            if (Hash(x, y, 82) > 0.97f) n *= 0.75f; // poros
            // Juntas de dilatacion cada medio tile.
            if (x % (TexSize / 2) < 2 || y % (TexSize / 2) < 2) n *= 0.7f;
            return new Color(n, n, n);
        }

        // ── Relieve ───────────────────────────────────────────────────────────────────────────

        /// <summary>Cuanto relieve lleva cada superficie: el ladrillo y el adoquin, mucho; el cesped, poco.</summary>
        static float ReliefFor(string key)
        {
            switch (key)
            {
                case "ladrillo": return 5f;
                case "adoquin": return 5f;
                case "chapa": return 4f;
                case "tablones": return 3f;
                case "tierra": return 2.5f;
                case "hormigon_tex": return 1.5f;
                case "asfalto": return 1.5f;
                default: return 1f;
            }
        }

        static float SmoothnessFor(string key)
        {
            if (key.StartsWith("cont") || key.StartsWith("galpon") || key.StartsWith("acoplado") || key == "vagon") return 0.32f;
            if (key.StartsWith("piso_playon") || key.StartsWith("casco")) return 0.25f;
            if (key.StartsWith("piso_Football")) return 0.08f;
            return 0.15f;
        }

        /// <summary>
        /// Mapa de normales a partir del brillo de la textura: lo oscuro es lo hundido. Va en RG
        /// con alfa 1, que es como URP lo lee cuando la textura no esta comprimida.
        /// </summary>
        static Texture2D NormalFromLuma(string key, Color[] pixels, int size, float strength)
        {
            var heights = new float[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                heights[i] = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            }

            var normals = new Color[pixels.Length];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float l = heights[y * size + Wrap(x - 1, size)];
                float r = heights[y * size + Wrap(x + 1, size)];
                float d = heights[Wrap(y - 1, size) * size + x];
                float u = heights[Wrap(y + 1, size) * size + x];
                var n = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
                normals[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = "Arena_" + key + "_normal",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            texture.SetPixels(normals);
            texture.Apply(true, true);
            return texture;
        }
    }
}
