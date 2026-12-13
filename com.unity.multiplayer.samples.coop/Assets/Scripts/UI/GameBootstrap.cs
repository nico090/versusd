using VersusD.CameraUtils;
using VersusD.Gameplay.UserInput;
using VersusD.Gameplay.VisualEffects;
using VersusD.Gameplay.UI.Style;
using UnityEngine;
using UnityEngine.Rendering;

namespace VersusD.Gameplay.UI
{
    /// <summary>
    /// El único arranque del cliente: qué sistemas se instalan, en qué orden, y una sola vez
    /// la decisión de si esta build dibuja algo.
    /// </summary>
    /// <remarks>
    /// <para>Antes cada sistema traía su propio <c>[RuntimeInitializeOnLoadMethod]</c> suelto —
    /// diecinueve de ellos— y su propia copia del guard de headless. Eso tenía dos problemas.
    /// El orden lo decidía Unity y no estaba escrito en ningún lado, así que no se podía leer
    /// ni cambiar; y el guard estaba copiado con tres criterios distintos, con cuatro sistemas
    /// que directamente no lo tenían y se instalaban también en el servidor dedicado.</para>
    ///
    /// <para>Cada sistema conserva su <c>Install()</c> y sus condiciones propias de plataforma
    /// —touch, móvil, disponibilidad—, que no son lo mismo que headless y siguen siendo asunto
    /// de cada uno. Lo que se fue de los diecinueve archivos es el atributo y la pregunta de si
    /// hay pantalla.</para>
    ///
    /// <para>Los bots no están acá: viven en otro assembly, corren del lado del servidor y se
    /// registran solos. Es el único arranque automático que queda fuera de esta lista.</para>
    /// </remarks>
    static class GameBootstrap
    {
        /// <summary>
        /// Si esta build no dibuja nada, y por lo tanto no instala nada de lo de abajo.
        /// </summary>
        /// <remarks>
        /// Es la unión de los dos criterios que estaban repartidos. `isBatchMode` sola no
        /// alcanza: un servidor dedicado levantado con `-nographics` sin `-batchmode` pasa ese
        /// filtro y no tiene con qué dibujar. Los dos sistemas más pesados de UI ya usaban las
        /// dos condiciones; ahora las usan todos.
        /// </remarks>
        static bool IsHeadless =>
            Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        /// <remarks>
        /// La calidad gráfica va antes de que cargue la primera escena: cambiarla después ya
        /// costó un frame renderizado con el nivel equivocado.
        /// </remarks>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeSceneLoad()
        {
            if (IsHeadless)
            {
                return;
            }

            GraphicsQuality.Install();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AfterSceneLoad()
        {
            if (IsHeadless)
            {
                return;
            }

            // Primero el restyler: pinta los canvas, y todo lo que se cuelgue encima
            // conviene que aparezca sobre una UI ya repintada.
            ToonMenuRestyler.Install();
            UIStyleSweep.Install();

            // Pantallas y paneles.
            PauseMenuUI.Install();
            // Sin tutoriales (ni el asistente, ni la guia del calentamiento, ni el cartel de
            // controles): se sacaron a pedido. Los archivos quedan por si vuelven.
            ModeSelectorUI.Install();
            ClubSelectorUI.Install();
            BolsoUI.Install();
            ClientRaidReporter.Install();
            InicioScreen.Install();
            VestuarioScreen.Install();

            // HUD de partida y señales del mundo.
            ZoneIndicatorHUD.Install();
            DeathmatchHUD.Install();
            RaidHUD.Install();
            ClientZoneVisuals.Install();
            ClientLootVisuals.Install();
            ClientArenaVisuals.Install();
            ClientArenaRestyle.Install();
            ClientStadiumVisuals.Install();
            ClientBarraTint.Install();
            ClientSceneLighting.Install();

            // Cámara, antes que el input que la mueve.
            CameraOrbitYaw.Install();
            MouseCameraOrbit.Install();
            TouchCameraOrbit.Install();
            ShoulderCamera.Install();
            MovementHUD.Install();
            ArenaMapUI.Install();

            // Controles en pantalla. Cada uno decide por su cuenta si esta plataforma
            // los quiere.
            MobileMovementJoystick.Install();
            MobileZoomBar.Install();
            TouchSkillAim.Install();
            // AimIndicator (la linea en el piso hacia donde va el tiro) no se instala mas: con la
            // camara al hombro la mira es la cruz del centro (pedido del 2026-12-11).

            // Último lo que se dibuja encima de todo.
            UIClickDiagnostics.Install();
            OnlineDiagnostics.Install();
        }
    }
}
