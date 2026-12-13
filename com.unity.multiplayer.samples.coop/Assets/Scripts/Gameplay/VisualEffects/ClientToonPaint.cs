using System.Collections.Generic;
using UnityEngine;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Cliente: materiales de un color liso con la misma luz toon que los personajes. Para todo lo
    /// que se arma en runtime (armas, palos, bombos, piedras, molotovs): con el material plano sin
    /// luz se veian de plastico, transparentes y sin contorno.
    /// </summary>
    /// <remarks>
    /// Copia el material del cuerpo de algun personaje (el shader toon) y le cambia el color. Si
    /// todavia no hay ningun personaje en escena, usa URP Lit opaco.
    /// </remarks>
    public static class ClientToonPaint
    {
        static readonly Dictionary<(Material, Color), Material> s_Materials = new Dictionary<(Material, Color), Material>();
        static readonly Dictionary<Material, Material> s_Toonified = new Dictionary<Material, Material>();
        static readonly Dictionary<(Material, int, int, int, int), Material> s_Detailed = new Dictionary<(Material, int, int, int, int), Material>();
        static readonly HashSet<Material> s_DetailSources = new HashSet<Material>();
        static Material s_Body;
        static Shader s_Toon;
        static bool s_ToonLoaded;

        /// <summary>El shader <c>VersusD/Toon</c>, o null si no esta o la placa no lo soporta.</summary>
        public static Shader ToonShader
        {
            get
            {
                if (s_ToonLoaded) return s_Toon;
                s_ToonLoaded = true;
                s_Toon = Resources.Load<Shader>("Shaders/VersusDToon");
                if (s_Toon != null && !s_Toon.isSupported) s_Toon = null;
                if (s_Toon == null) Debug.LogWarning("[Toon] No esta el shader VersusD/Toon: queda el sombreado de fabrica.");
                return s_Toon;
            }
        }

        /// <summary>
        /// La copia con <c>VersusD/Toon</c> de un material toon o URP Lit opaco; el mismo si no
        /// corresponde (transparente, de efecto, ya convertido). Las propiedades con el mismo
        /// nombre pasan solas; la textura y el color de URP Lit se copian a mano.
        /// </summary>
        public static Material Toonify(Material source, bool rim)
        {
            var toon = ToonShader;
            if (source == null || toon == null || source.shader == toon || !Usable(source)) return source;
            string name = source.shader != null ? source.shader.name : string.Empty;
            bool fromToon = name.Contains("Toon");
            bool fromLit = name == "Universal Render Pipeline/Lit" || name == "Universal Render Pipeline/Simple Lit";
            if (!fromToon && !fromLit) return source;
            if (s_Toonified.TryGetValue(source, out var cached) && cached != null) return cached;

            var material = new Material(source) { name = source.name + " (toon)" };
            Texture texture = null;
            Vector2 tiling = Vector2.one, offset = Vector2.zero;
            Color colour = Color.white;
            if (fromLit)
            {
                if (source.HasProperty("_BaseMap"))
                {
                    texture = source.GetTexture("_BaseMap");
                    tiling = source.GetTextureScale("_BaseMap");
                    offset = source.GetTextureOffset("_BaseMap");
                }

                if (source.HasProperty("_BaseColor")) colour = source.GetColor("_BaseColor");
            }

            material.shader = toon;
            if (fromLit)
            {
                material.SetTexture("_MainTex", texture != null ? texture : Texture2D.whiteTexture);
                material.SetTextureScale("_MainTex", tiling);
                material.SetTextureOffset("_MainTex", offset);
                material.SetColor("_Color", colour);
            }

            Tune(material, rim);
            s_Toonified[source] = material;
            s_Toonified[material] = material;
            return material;
        }

        /// <summary>
        /// La copia de un material <c>VersusD/Toon</c> con el detalle de superficie prendido (tela,
        /// madera, chapa...). Una copia por combinacion, compartida entre todos los que la usan:
        /// el SRP Batcher los sigue juntando. El mismo material si no es toon.
        /// </summary>
        public static Material WithDetail(Material toon, int kind, int space, float strength, float scale)
        {
            if (toon == null || ToonShader == null || toon.shader != ToonShader || strength <= 0f) return toon;
            if (s_DetailSources.Contains(toon)) return toon;
            var key = (toon, kind, space, Mathf.RoundToInt(strength * 1000f), Mathf.RoundToInt(scale * 10000f));
            if (s_Detailed.TryGetValue(key, out var cached) && cached != null) return cached;

            var material = new Material(toon) { name = toon.name + " (detalle)" };
            material.SetFloat("_DetailKind", kind);
            material.SetFloat("_DetailSpace", space);
            material.SetFloat("_DetailStrength", strength);
            material.SetFloat("_DetailScale", scale);
            s_Detailed[key] = material;
            s_DetailSources.Add(material);
            return material;
        }

        /// <summary>Si el material ya es una copia con detalle hecha por <see cref="WithDetail"/>.</summary>
        public static bool HasDetail(Material material) => material != null && s_DetailSources.Contains(material);

        /// <summary>Los valores del toon de la casa: corte nitido, borde fino solo en personajes.</summary>
        public static void Tune(Material material, bool rim)
        {
            material.SetFloat("_ShadeEdge", 0.05f);
            material.SetFloat("_ShadeSoft", 0.035f);
            material.SetFloat("_RimAmount", 0.74f);
            material.SetFloat("_RimThreshold", 0.2f);
            material.SetFloat("_RimStrength", rim ? 0.5f : 0f);
            material.SetColor("_ShadeColor", new Color(0.62f, 0.53f, 0.74f, 1f));
            material.renderQueue = -1;
        }

        /// <summary>Un material toon de ese color, copiado de <paramref name="source"/> o del cuerpo de cualquiera.</summary>
        public static Material Paint(Color colour, Material source = null, string name = "Pintado")
        {
            if (source == null || !Usable(source)) source = Body();
            if (s_Materials.TryGetValue((source, colour), out var cached) && cached != null) return cached;

            Material material;
            if (ToonShader != null)
            {
                material = source != null && source.shader == ToonShader ? new Material(source) : new Material(ToonShader);
                Tune(material, rim: false);
            }
            else
            {
                material = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            }

            material.name = name;
            foreach (var p in new[] { "_MainTex", "_BaseMap" })
            {
                if (material.HasProperty(p)) material.SetTexture(p, Texture2D.whiteTexture);
            }

            foreach (var p in new[] { "_Color", "_BaseColor" })
            {
                if (material.HasProperty(p)) material.SetColor(p, new Color(colour.r, colour.g, colour.b, 1f));
            }

            // Opaco siempre: transparente no lleva contorno ni sombra y se ve barato.
            material.renderQueue = -1;
            s_Materials[(source, colour)] = material;
            return material;
        }

        /// <summary>El material toon del cuerpo de algun personaje en escena.</summary>
        static Material Body()
        {
            if (s_Body != null) return s_Body;
            foreach (var skinned in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
            {
                var m = skinned.sharedMaterial;
                if (m != null && m.shader != null && m.shader.name.Contains("Toon") && Usable(m))
                {
                    s_Body = m;
                    break;
                }
            }

            return s_Body;
        }

        /// <summary>Lo transparente (sigilo a mitad de camino) no sirve de molde.</summary>
        static bool Usable(Material m) => m.renderQueue < (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }
}
