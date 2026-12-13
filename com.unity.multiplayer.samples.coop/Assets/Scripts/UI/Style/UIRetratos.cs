using System.Collections.Generic;
using UnityEngine;

namespace VersusD.Gameplay.UI.Style
{
    /// <summary>
    /// Los retratos 2D de los cuatro puestos, dibujados como en la lamina de personajes nuevos y
    /// vestidos con los colores de la barra.
    /// </summary>
    /// <remarks>
    /// <para>Cada puesto trae dos PNG en <c>Resources/UI/Retratos</c> (como <c>.bytes</c>, asi se
    /// leen sin tocar ajustes de importacion): el retrato con la ropa de la barra en negro, y una
    /// mascara con cuanto pesa en cada pixel el color principal (rojo) y el secundario (verde).
    /// El color final es <c>base + peso × color</c>: exacto, porque el dibujo mezcla los colores
    /// de forma lineal (degrade, borde, antialias). Los genero el script de la lamina con Chrome
    /// headless, pintando la ropa en negro, en principal blanco y en secundario blanco.</para>
    /// </remarks>
    public static class UIRetratos
    {
        /// <summary>En el orden de los puestos del vestuario: tanque, de lejos, el que arma, picaro.</summary>
        static readonly string[] k_Names = { "Caudillo", "Chucky", "Turro", "Gacho" };

        const string k_Folder = "UI/Retratos/Retrato_";
        const int k_MaxCached = 12;

        static readonly Dictionary<int, (Color32[] baseColors, Color32[] mask, int width, int height)> s_Raw =
            new Dictionary<int, (Color32[], Color32[], int, int)>();

        static readonly Dictionary<(int, Color32, Color32), Sprite> s_Sprites = new Dictionary<(int, Color32, Color32), Sprite>();

        /// <summary>El retrato del puesto <paramref name="puesto"/> (0 a 3) con esos colores, o null.</summary>
        public static Sprite For(int puesto, Color primary, Color secondary)
        {
            if (puesto < 0 || puesto >= k_Names.Length) return null;
            Color32 p = primary, s = secondary;
            var key = (puesto, p, s);
            if (s_Sprites.TryGetValue(key, out var cached) && cached != null) return cached;
            if (!TryRaw(puesto, out var raw)) return null;

            if (s_Sprites.Count >= k_MaxCached) Clear();

            var pixels = new Color32[raw.baseColors.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                var b = raw.baseColors[i];
                var m = raw.mask[i];
                float wp = m.r / 255f, ws = m.g / 255f;
                pixels[i] = new Color32(
                    (byte)Mathf.Min(255, b.r + wp * p.r + ws * s.r),
                    (byte)Mathf.Min(255, b.g + wp * p.g + ws * s.g),
                    (byte)Mathf.Min(255, b.b + wp * p.b + ws * s.b),
                    b.a);
            }

            var texture = new Texture2D(raw.width, raw.height, TextureFormat.RGBA32, false)
            {
                name = "Retrato_" + k_Names[puesto],
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, raw.width, raw.height), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = texture.name;
            s_Sprites[key] = sprite;
            return sprite;
        }

        static bool TryRaw(int puesto, out (Color32[] baseColors, Color32[] mask, int width, int height) raw)
        {
            if (s_Raw.TryGetValue(puesto, out raw)) return true;

            var image = Read(k_Folder + k_Names[puesto]);
            var mask = Read(k_Folder + k_Names[puesto] + "_Mascara");
            if (image == null || mask == null || image.width != mask.width || image.height != mask.height)
            {
                Debug.LogWarning($"[Retratos] Falta el retrato de {k_Names[puesto]} en Resources/{k_Folder}.");
                if (image != null) Object.Destroy(image);
                if (mask != null) Object.Destroy(mask);
                raw = default;
                return false;
            }

            raw = (image.GetPixels32(), mask.GetPixels32(), image.width, image.height);
            Object.Destroy(image);
            Object.Destroy(mask);
            s_Raw[puesto] = raw;
            return true;
        }

        static Texture2D Read(string path)
        {
            var asset = Resources.Load<TextAsset>(path);
            if (asset == null) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            bool ok = texture.LoadImage(asset.bytes);
            Resources.UnloadAsset(asset);
            if (ok) return texture;
            Object.Destroy(texture);
            return null;
        }

        static void Clear()
        {
            foreach (var sprite in s_Sprites.Values)
            {
                if (sprite == null) continue;
                Object.Destroy(sprite.texture);
                Object.Destroy(sprite);
            }

            s_Sprites.Clear();
        }
    }
}
