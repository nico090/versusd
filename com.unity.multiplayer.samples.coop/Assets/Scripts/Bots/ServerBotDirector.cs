using VersusD.Gameplay.GameState;
using VersusD.Gameplay.GameplayObjects.Character;
using UnityEngine;

namespace VersusD.Gameplay.Bots
{
    /// <summary>
    /// Conecta <see cref="ServerBotManager"/> con la interfaz que espera el gameplay.
    /// </summary>
    /// <remarks>
    /// Es todo lo que el gameplay ve de los bots. Cada metodo reenvia a la API estatica que
    /// ya tenia <see cref="ServerBotManager"/>, asi que el comportamiento no cambia: sigue
    /// siendo el manager el que decide cuando crearse.
    /// </remarks>
    sealed class ServerBotDirector : IBotDirector
    {
        /// <remarks>
        /// Se registra antes de que cargue la primera escena, porque la seleccion de personaje
        /// pide bots apenas arranca su estado de servidor. Corre tambien en el servidor
        /// dedicado headless, que es justamente donde los bots tienen que existir.
        /// </remarks>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            BotDirector.Current = new ServerBotDirector();
        }

        public bool IsBot(ulong clientId) => ServerBotManager.IsBot(clientId);

        public void TryAttachBrain(ulong clientId, ServerCharacter character) =>
            ServerBotManager.TryAttachBrain(clientId, character);

        public void BeginCharSelect(ServerCharSelectState charSelectState) =>
            ServerBotManager.EnsureInstance()?.BeginCharSelect(charSelectState);

        public void EndCharSelect() => ServerBotManager.Instance?.EndCharSelect();

        public bool HoldSessionOpen() => ServerBotManager.Instance != null && ServerBotManager.Instance.HoldSessionOpen();
    }
}
