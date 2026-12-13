using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace VersusD.Gameplay.UI.Style
{
    /// <summary>
    /// Las tres letras del juego (docs/ARTE.md): Anton para titulos, botones principales y el
    /// marcador; Barlow para el texto corrido; y la fuente de iconos de Tabler.
    /// </summary>
    /// <remarks>
    /// <para>Los .ttf viven en <c>Resources/UI/Fonts</c> y los <see cref="TMP_FontAsset"/> se arman
    /// aca, en runtime y dinamicos: TextMeshPro rasteriza cada caracter la primera vez que se usa.
    /// Asi no hay un asset de fuente que regenerar desde el Editor cuando se suma un icono o una
    /// letra, y no hay nada en disco que el Editor pueda pisar.</para>
    ///
    /// <para>La fuente de iconos va de fallback de las otras dos: un icono se escribe dentro de
    /// cualquier texto como un caracter mas (<c>$"{UIGlyphs.Trophy} 3"</c>), sin una imagen
    /// aparte, y toma el color y el tamaño del texto.</para>
    /// </remarks>
    public static class UIFonts
    {
        const string k_Folder = "UI/Fonts/";

        static TMP_FontAsset s_Display;
        static TMP_FontAsset s_Body;
        static TMP_FontAsset s_BodyStrong;
        static TMP_FontAsset s_Icons;
        static bool s_Failed;

        /// <summary>Anton: titulos, botones principales, marcador. Una sola variante, ya pesada.</summary>
        public static TMP_FontAsset Display { get { Ensure(); return s_Display; } }

        /// <summary>Barlow Regular: texto corrido, descripciones, ayudas.</summary>
        public static TMP_FontAsset Body { get { Ensure(); return s_Body; } }

        /// <summary>Barlow SemiBold: botones secundarios, etiquetas, numeros chicos.</summary>
        public static TMP_FontAsset BodyStrong { get { Ensure(); return s_BodyStrong; } }

        /// <summary>Los iconos de Tabler solos, para un icono suelto (un boton de poder).</summary>
        public static TMP_FontAsset Icons { get { Ensure(); return s_Icons; } }

        static void Ensure()
        {
            if (s_Display != null || s_Failed) return;

            s_Icons = Create("VersusDIcons", 64, 512);
            var bold = Create("Barlow-Bold", 72, 1024);
            s_Body = Create("Barlow-Regular", 72, 1024);
            s_BodyStrong = Create("Barlow-SemiBold", 72, 1024);
            s_Display = Create("Anton-Regular", 90, 1024);

            if (s_Display == null || s_Body == null)
            {
                // Sin las fuentes el juego sigue con la de TextMeshPro: feo, pero legible.
                s_Failed = true;
                Debug.LogError("[UI] No se pudieron cargar las fuentes de Resources/UI/Fonts.");
                return;
            }

            if (s_BodyStrong == null) s_BodyStrong = s_Body;
            if (bold != null) s_Body.fontWeightTable[7].regularTypeface = bold; // <b> en Barlow

            // Anton no tiene todos los signos: lo que le falte lo pone Barlow, y los iconos
            // llegan por la fuente de Tabler en las tres.
            AddFallback(s_Display, s_Body);
            AddFallback(s_Display, s_Icons);
            AddFallback(s_Body, s_Icons);
            AddFallback(s_BodyStrong, s_Icons);
        }

        static TMP_FontAsset Create(string file, int samplingSize, int atlas)
        {
            var font = Resources.Load<Font>(k_Folder + file);
            if (font == null)
            {
                Debug.LogWarning($"[UI] Falta la fuente {k_Folder}{file}.");
                return null;
            }

            var asset = TMP_FontAsset.CreateFontAsset(font, samplingSize, samplingSize / 10, GlyphRenderMode.SDFAA,
                atlas, atlas, AtlasPopulationMode.Dynamic, true);
            if (asset != null) asset.name = file;
            return asset;
        }

        static void AddFallback(TMP_FontAsset to, TMP_FontAsset fallback)
        {
            if (to == null || fallback == null || to == fallback) return;
            to.fallbackFontAssetTable ??= new List<TMP_FontAsset>();
            if (!to.fallbackFontAssetTable.Contains(fallback)) to.fallbackFontAssetTable.Add(fallback);
        }
    }
}
