using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace VersusD.Editor.Build
{
    /// <summary>
    /// Los dos builds que se despliegan: el servidor dedicado (Linux, headless) y el cliente de
    /// navegador (WebGL). Un menu y un punto de entrada de linea de comandos para cada uno.
    /// </summary>
    /// <remarks>
    /// <para>Cada build sale a su propia carpeta dentro de <c>Builds/</c>. Importa para el
    /// servidor: la imagen de Docker copia la carpeta entera, y si el WebGL estuviera al lado
    /// viajaria adentro de cada contenedor.</para>
    ///
    /// <para>El WebGL se comprime con gzip y con <i>decompression fallback</i> prendido. Sin el
    /// fallback, el servidor web tiene que mandar <c>Content-Encoding: gzip</c> para los
    /// <c>.gz</c>, y cualquier hosting que no lo haga (la mayoria, configurados por defecto) da
    /// una pantalla negra con un error de descompresion. Con el fallback, el loader descomprime
    /// solo si hace falta y el build anda en cualquier lado. Cuesta unos milisegundos al cargar.</para>
    ///
    /// <para>La guia completa, con Docker, puertos y certificados, esta en
    /// <c>docs/DEPLOY.md</c>.</para>
    /// </remarks>
    static class ReleaseBuilds
    {
        const string k_Menu = "Boss Room/Release Builds/";

        static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        public static string ServerDirectory => Path.Combine(ProjectRoot, "Builds", "Server");
        public static string WebGLDirectory => Path.Combine(ProjectRoot, "Builds", "WebGL");
        public static string PreviewDirectory => Path.Combine(ProjectRoot, "Builds", "Preview");

        /// <summary>El nombre que espera <c>master-server/Dockerfile.gameserver</c>.</summary>
        const string k_ServerExecutable = "VersusD.x86_64";

        [MenuItem(k_Menu + "Servidor dedicado (Linux)", false, 0)]
        static void BuildServerMenu()
        {
            if (BuildServer())
            {
                EditorUtility.RevealInFinder(ServerDirectory);
            }
        }

        [MenuItem(k_Menu + "Cliente de navegador (WebGL)", false, 1)]
        static void BuildWebGLMenu()
        {
            if (BuildWebGL())
            {
                EditorUtility.RevealInFinder(WebGLDirectory);
            }
        }

        /// <summary>
        /// Para batch mode:
        /// <c>Unity -batchmode -quit -projectPath … -executeMethod VersusD.Editor.Build.ReleaseBuilds.BuildServerCommandLine</c>
        /// </summary>
        public static void BuildServerCommandLine() => EditorApplication.Exit(BuildServer() ? 0 : 1);

        /// <summary>
        /// Para batch mode:
        /// <c>Unity -batchmode -quit -projectPath … -executeMethod VersusD.Editor.Build.ReleaseBuilds.BuildWebGLCommandLine</c>
        /// </summary>
        public static void BuildWebGLCommandLine() => EditorApplication.Exit(BuildWebGL() ? 0 : 1);

        /// <summary>
        /// Cliente de Windows para revisar el arte con <c>-artshots CARPETA -artmode N</c>
        /// (ver <c>ArtShots</c>). Tambien sirve para probar como host sin abrir el Editor.
        /// </summary>
        public static void BuildPreviewCommandLine()
        {
            var options = new BuildPlayerOptions
            {
                scenes = EnabledScenes(),
                target = BuildTarget.StandaloneWindows64,
                locationPathName = Path.Combine(PreviewDirectory, "VersusD.exe"),
                options = BuildOptions.None,
            };
            EditorApplication.Exit(Run("Cliente Windows (vista previa)", options, PreviewDirectory) ? 0 : 1);
        }

        public static bool BuildServer()
        {
            var options = new BuildPlayerOptions
            {
                scenes = EnabledScenes(),
                target = BuildTarget.StandaloneLinux64,
                subtarget = (int)StandaloneBuildSubtarget.Server,
                locationPathName = Path.Combine(ServerDirectory, k_ServerExecutable),
                options = BuildOptions.None,
            };

            return Run("Servidor dedicado", options, ServerDirectory);
        }

        public static bool BuildWebGL()
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;

            var options = new BuildPlayerOptions
            {
                scenes = EnabledScenes(),
                target = BuildTarget.WebGL,
                locationPathName = WebGLDirectory,
                options = BuildOptions.None,
            };

            return Run("WebGL", options, WebGLDirectory);
        }

        static bool Run(string label, BuildPlayerOptions options, string directory)
        {
            if (options.scenes.Length == 0)
            {
                Debug.LogError($"[Build] {label}: no hay escenas habilitadas en Build Settings.");
                return false;
            }

            // Limpio antes: un archivo viejo que el build nuevo ya no genera (un .data de otra
            // version, un .so que se renombro) termina copiado a la imagen igual.
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }

            Directory.CreateDirectory(directory);

            Debug.Log($"[Build] {label} → {options.locationPathName} ({options.scenes.Length} escenas)");
            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[Build] {label} fallo: {summary.result}, {summary.totalErrors} errores.");
                return false;
            }

            Debug.Log($"[Build] {label} listo en {summary.totalTime.TotalSeconds:0}s, " +
                      $"{summary.totalSize / (1024f * 1024f):0.0} MB.");
            return true;
        }

        static string[] EnabledScenes() =>
            EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
    }
}
