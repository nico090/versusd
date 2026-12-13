using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// El ambiente de las pantallas con personajes fuera de la arena: el menu, la seleccion y el
    /// final de partida.
    /// </summary>
    /// <remarks>
    /// <para>Las tres escenas traian el ambiente en "Flat" con el color en negro: la unica luz
    /// era la de los focos, y el lado de un personaje que no les daba quedaba negro puro.
    /// docs/ARTE.md: "el ambiente nunca es negro". Aca va un relleno de tres colores, calido
    /// arriba y oscuro abajo, como la luz de tarde del resto del juego.</para>
    ///
    /// <para>En codigo y no en la escena por la misma razon que el resto del restyle: una escena
    /// editada en disco con el Editor abierto se pisa sola. La arena tiene su propia luz por
    /// mapa, en <see cref="ClientArenaRestyle"/>.</para>
    /// </remarks>
    public static class ClientSceneLighting
    {
        static bool s_Installed;

        public static void Install()
        {
            if (s_Installed || Application.isBatchMode) return;
            s_Installed = true;
            SceneManager.activeSceneChanged += (_, next) => Apply(next);
            Apply(SceneManager.GetActiveScene());
        }

        static void Apply(Scene scene)
        {
            switch (scene.name)
            {
                case "MainMenu":
                case "CharSelect":
                case "PostGame":
                    break;
                default:
                    return;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.55f, 0.52f);
            RenderSettings.ambientEquatorColor = new Color(0.36f, 0.34f, 0.38f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.13f, 0.16f);
        }
    }
}
