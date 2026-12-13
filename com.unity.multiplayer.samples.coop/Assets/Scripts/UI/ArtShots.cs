using System.Collections;
using System.IO;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;
using VersusD.ConnectionManagement;
using VersusD.Gameplay.Configuration;
using VersusD.Gameplay.GameplayObjects.Character;
using VersusD.Gameplay.GameState;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// Recorrido automatico para revisar el arte: con <c>-artshots CARPETA</c> el juego hostea
    /// solo, elige puesto, entra a la partida del modo <c>-artmode N</c> y saca capturas del menu,
    /// de la eleccion, de la arena (con HUD y desde arriba) y un primer plano de cada personaje.
    /// Despues se cierra.
    /// </summary>
    /// <remarks>
    /// Es una herramienta de desarrollo: sin el argumento no hace nada. Existe porque el arte se
    /// arma en runtime (texturas y modelos en codigo) y no hay otra forma de verlo sin jugar.
    /// </remarks>
    public class ArtShots : MonoBehaviour
    {
        string m_Folder;
        GameMode m_Mode;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string folder = Argument("-artshots");
            if (string.IsNullOrEmpty(folder) || Application.isBatchMode) return;

            var go = new GameObject("ArtShots");
            DontDestroyOnLoad(go);
            var shots = go.AddComponent<ArtShots>();
            shots.m_Folder = folder;
            int.TryParse(Argument("-artmode") ?? "0", out int mode);
            shots.m_Mode = (GameMode)mode;

            // El selector de modo aplica la preferencia guardada cuando el lider abre la sala.
            PlayerPrefs.SetInt("VersusD.PreferredMode", mode);
            PlayerPrefs.SetInt("VersusD.PreferredClub", int.TryParse(Argument("-artclub") ?? "0", out int club) ? club : 0);
            PlayerPrefs.SetInt("VersusD.TutorialSeen", 1);
        }

        static string Argument(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name) return args[i + 1];
            }

            return null;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(m_Folder);
            string prefix = ((int)m_Mode) + "_" + m_Mode + "_";
            Debug.Log($"[ArtShots] Capturas en {m_Folder}, modo {m_Mode}.");

            yield return WaitScene("MainMenu", 6f);
            yield return Shot(prefix + "01_menu");

            var connection = FindAnyObjectByType<ConnectionManager>();
            if (connection == null)
            {
                Debug.LogError("[ArtShots] No hay ConnectionManager.");
                Application.Quit(2);
                yield break;
            }

            connection.StartHostIp("Arte", "127.0.0.1", 7781);

            yield return WaitScene("CharSelect", 4f);
            var selection = FindAnyObjectByType<NetworkCharSelection>();
            if (selection != null)
            {
                selection.CmdSetMode(m_Mode);
                yield return new WaitForSeconds(1f);
                selection.CmdChangeSeat(int.TryParse(Argument("-artseat") ?? "0", out int seat) ? seat : 0, false);
                yield return new WaitForSeconds(2f);
            }

            yield return Shot(prefix + "02_eleccion");

            if (selection != null)
            {
                selection.CmdChangeSeat(int.TryParse(Argument("-artseat") ?? "0", out int seat) ? seat : 0, true);
            }

            yield return WaitScene("BossRoom", 12f);
            yield return Shot(prefix + "03_partida");

            yield return Aerial(prefix + "04_aerea");

            int n = 0;
            foreach (var character in FindObjectsByType<ServerCharacter>(FindObjectsSortMode.None))
            {
                if (n >= 6) break;
                yield return Portrait(character.transform, prefix + "05_personaje_" + n++);
            }

            yield return new WaitForSeconds(15f);
            yield return Shot(prefix + "06_partida_despues");

            Debug.Log("[ArtShots] Listo.");
            Application.Quit(0);
        }

        static IEnumerator WaitScene(string scene, float settle)
        {
            float deadline = Time.realtimeSinceStartup + 90f;
            while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(settle);
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(m_Folder, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log($"[ArtShots] {path}");
            yield return null;
            yield return null;
        }

        IEnumerator Aerial(string name)
        {
            if (!ArenaBuilder.TryGetPlayBounds(out var min, out var max)) yield break;
            var centre = (min + max) * 0.5f;
            float span = Mathf.Max(max.x - min.x, max.z - min.z);
            yield return Render(name, centre + new Vector3(0f, span * 0.75f, -span * 0.55f), centre, 50f);
        }

        IEnumerator Portrait(Transform target, string name)
        {
            var look = target.position + Vector3.up * 1.1f;
            var from = look + target.forward * 3.2f + Vector3.up * 0.6f + target.right * 0.8f;
            yield return Render(name, from, look, 35f);
        }

        IEnumerator Render(string name, Vector3 from, Vector3 at, float fov)
        {
            yield return new WaitForEndOfFrame();

            var go = new GameObject("ArtShotsCamera");
            var camera = go.AddComponent<Camera>();
            camera.transform.position = from;
            camera.transform.LookAt(at);
            camera.fieldOfView = fov;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 500f;

            var main = Camera.main;
            if (main != null)
            {
                camera.clearFlags = main.clearFlags;
                camera.backgroundColor = main.backgroundColor;
                camera.cullingMask = main.cullingMask;
            }

            var rt = new RenderTexture(1600, 900, 24);
            camera.targetTexture = rt;
            camera.Render();

            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;

            string path = Path.Combine(m_Folder, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Debug.Log($"[ArtShots] {path}");

            camera.targetTexture = null;
            Destroy(rt);
            Destroy(texture);
            Destroy(go);
        }
    }
}
