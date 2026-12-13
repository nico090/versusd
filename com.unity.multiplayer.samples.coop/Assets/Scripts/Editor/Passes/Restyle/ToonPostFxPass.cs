using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VersusD.Editor
{
    /// <summary>
    /// Paso 11 del pipeline de estilo: la imagen toon con los colores de Caminito. Saturacion
    /// alta, contraste firme, luces calidas de sol y sombras que no se ensucian: colores planos
    /// de dibujo animado. Sin grano y sin aberracion: el toon es limpio.
    /// </summary>
    /// <remarks>
    /// <para>Toca un solo asset: el VolumeProfile compartido que usan el menu y la arena
    /// (<c>Assets/URP/PostProcessProfile.asset</c>), igual que el paso 7. No toca prefabs, ni
    /// materiales, ni los assets de pipeline: el HDR queda como este.</para>
    ///
    /// <para><b>Backup fuera del proyecto, antes de escribir.</b> Por la regla de
    /// <c>docs/EDITOR-PASSES.md</c>: un backup adentro de <c>Assets/</c> se puede vaciar con un
    /// assembly roto. Cada corrida guarda un <c>.json</c> con fecha al lado de la carpeta del
    /// proyecto, con cada componente del perfil tal como estaba, y si no lo puede escribir no
    /// toca nada. El revert pide cual backup usar y deja el perfil exactamente como estaba,
    /// incluyendo sacar los componentes que el pase agrego.</para>
    ///
    /// <para>Se puede apretar dos veces: la segunda guarda un backup del estado toon y vuelve
    /// a poner los mismos numeros. Para volver al estilo anterior hay que elegir el backup de la
    /// primera corrida.</para>
    ///
    /// <para>El resto del look vive en runtime: el skin de la UI (HudSkin, ToonMenuSkin,
    /// UIPaletteRecolor), el tinte de barra y la cancha.</para>
    /// </remarks>
    public static class ToonPostFxPass
    {
        const string k_ProfilePath = "Assets/URP/PostProcessProfile.asset";
        const string k_BackupPrefix = "_toon_postfx_backup_";

        // ── El look. Estos son los diales. ────────────────────────────────────────────────────

        // Un bloom chico: lo que brilla en un dibujo animado es un destello, no una niebla.
        const float k_BloomThreshold = 1.0f;
        const float k_BloomIntensity = 0.5f;

        // Colores de fachada de Caminito: saturados y firmes, sin quemar las luces.
        const float k_PostExposure = 0.55f;
        const float k_Contrast = 22f;
        const float k_Saturation = 40f;

        // Sombras levemente azules (la chapa a la sombra) y luces calidas de sol.
        static readonly Vector4 k_Lift = new Vector4(0.96f, 0.98f, 1.06f, 0f);
        static readonly Vector4 k_Gamma = new Vector4(1f, 1f, 1f, 0.02f);
        static readonly Vector4 k_Gain = new Vector4(1.06f, 1.03f, 0.94f, 0f);

        const float k_Temperature = 8f;
        const float k_Tint = 0f;

        const float k_VignetteIntensity = 0.22f;

        // Toon limpio: sin aberracion y sin grano. Se ponen en cero (no se sacan) para que el
        // revert los encuentre igual que el backup.
        const float k_ChromaticAberration = 0f;
        const FilmGrainLookup k_GrainType = FilmGrainLookup.Thin1;
        const float k_GrainIntensity = 0f;
        const float k_GrainResponse = 0.8f;

        [MenuItem("Boss Room/Style/11. Toon Post FX (colores de Caminito)")]
        public static void Apply()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(k_ProfilePath);
            if (profile == null)
            {
                EditorUtility.DisplayDialog("Toon Post FX", $"No hay VolumeProfile en {k_ProfilePath}.", "OK");
                return;
            }

            string backup = WriteBackup(profile);
            if (backup == null)
            {
                return;
            }

            if (profile.TryGet(out Bloom bloom))
            {
                bloom.threshold.Override(k_BloomThreshold);
                bloom.intensity.Override(k_BloomIntensity);
                bloom.tint.Override(Color.white);
            }

            GetOrAdd(profile, out ColorAdjustments colour);
            colour.postExposure.Override(k_PostExposure);
            colour.contrast.Override(k_Contrast);
            colour.saturation.Override(k_Saturation);

            GetOrAdd(profile, out LiftGammaGain lgg);
            lgg.lift.Override(k_Lift);
            lgg.gamma.Override(k_Gamma);
            lgg.gain.Override(k_Gain);

            GetOrAdd(profile, out WhiteBalance whiteBalance);
            whiteBalance.temperature.Override(k_Temperature);
            whiteBalance.tint.Override(k_Tint);

            GetOrAdd(profile, out Vignette vignette);
            vignette.intensity.Override(k_VignetteIntensity);
            vignette.color.Override(Color.black);

            GetOrAdd(profile, out ChromaticAberration fringe);
            fringe.intensity.Override(k_ChromaticAberration);

            GetOrAdd(profile, out FilmGrain grain);
            grain.type.Override(k_GrainType);
            grain.intensity.Override(k_GrainIntensity);
            grain.response.Override(k_GrainResponse);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            Debug.Log($"[Toon] Perfil regradeado. Backup: {backup}. " +
                      "'Revert Toon Post FX...' lo deja como estaba.");
        }

        [MenuItem("Boss Room/Style/Revert Toon Post FX...")]
        public static void Revert()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(k_ProfilePath);
            if (profile == null)
            {
                EditorUtility.DisplayDialog("Toon Post FX", $"No hay VolumeProfile en {k_ProfilePath}.", "OK");
                return;
            }

            string path = EditorUtility.OpenFilePanel("Backup del perfil a restaurar", BackupDirectory(), "json");
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            BackupFile file;
            try
            {
                file = JsonUtility.FromJson<BackupFile>(File.ReadAllText(path));
            }
            catch (Exception exception)
            {
                EditorUtility.DisplayDialog("Toon Post FX", $"No se pudo leer el backup:\n{exception.Message}", "OK");
                return;
            }

            if (file == null || file.Components == null || file.Components.Count == 0)
            {
                // Un backup vacio es la firma del modo de falla que ya costo una vez: no se usa.
                EditorUtility.DisplayDialog("Toon Post FX",
                    "El backup no tiene componentes. No se restaura nada.", "OK");
                return;
            }

            var keep = new HashSet<Type>();
            foreach (var entry in file.Components)
            {
                var type = Type.GetType(entry.Type);
                if (type == null || !typeof(VolumeComponent).IsAssignableFrom(type)) continue;
                keep.Add(type);

                var component = profile.components.FirstOrDefault(c => c != null && c.GetType() == type)
                                ?? profile.Add(type);
                EditorJsonUtility.FromJsonOverwrite(entry.Json, component);
            }

            // Lo que el pase agrego y no estaba antes, se va.
            foreach (var component in profile.components.ToList())
            {
                if (component != null && !keep.Contains(component.GetType()))
                {
                    profile.Remove(component.GetType());
                }
            }

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Toon] Perfil restaurado desde {path} ({file.Created}).");
        }

        // ── Backup ────────────────────────────────────────────────────────────────────────────

        [Serializable]
        class BackupEntry
        {
            public string Type;
            public string Json;
        }

        [Serializable]
        class BackupFile
        {
            public string Created;
            public string Profile;
            public List<BackupEntry> Components = new List<BackupEntry>();
        }

        static string BackupDirectory() =>
            Directory.GetParent(Application.dataPath)?.Parent?.FullName
            ?? Directory.GetParent(Application.dataPath)?.FullName
            ?? ".";

        static string WriteBackup(VolumeProfile profile)
        {
            var file = new BackupFile
            {
                Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                Profile = k_ProfilePath,
            };

            foreach (var component in profile.components)
            {
                if (component == null) continue;
                file.Components.Add(new BackupEntry
                {
                    Type = component.GetType().AssemblyQualifiedName,
                    Json = EditorJsonUtility.ToJson(component),
                });
            }

            if (file.Components.Count == 0)
            {
                EditorUtility.DisplayDialog("Toon Post FX",
                    "El perfil llego sin componentes. Puede ser un assembly roto deserializandolo " +
                    "mal: no se toca nada hasta que compile limpio.", "OK");
                return null;
            }

            string path = Path.Combine(BackupDirectory(), $"{k_BackupPrefix}{DateTime.Now:yyyy-MM-dd_HHmmss}.json");
            try
            {
                File.WriteAllText(path, JsonUtility.ToJson(file, true));
                return path;
            }
            catch (Exception exception)
            {
                EditorUtility.DisplayDialog("Toon Post FX",
                    $"No se pudo escribir el backup, no se toca nada:\n{exception.Message}", "OK");
                return null;
            }
        }

        static void GetOrAdd<T>(VolumeProfile profile, out T component) where T : VolumeComponent
        {
            if (!profile.TryGet(out component))
            {
                component = profile.Add<T>();
            }
        }
    }
}
