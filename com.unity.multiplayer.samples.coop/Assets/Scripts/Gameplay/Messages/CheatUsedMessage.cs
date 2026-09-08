using VersusD.Utils;
using Mirror;

namespace VersusD.Gameplay.Messages
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD

    public struct CheatUsedMessage : NetworkMessage
    {
        public string CheatUsed;
        public string CheaterName;
    }

#endif
}
