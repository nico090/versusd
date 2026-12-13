using UnityEditor;

namespace VersusD.Editor
{
    /// <summary>
    /// Elige contra que master juega el Editor (por defecto, el local), sin tocar <c>MasterServerConfig.asset</c>: se
    /// guarda en EditorPrefs (de esta maquina) y lo lee <c>MasterServerFacade</c>.
    /// </summary>
    public static class MasterServerTarget
    {
        const string k_Local = "Boss Room/Master Server/Local (localhost 8001)";
        const string k_Asset = "Boss Room/Master Server/El del asset";

        /// <summary>La misma clave que MasterServerFacade.EditorOverrideKey (este assembly no lo referencia).</summary>
        const string k_Key = "VersusD.MasterUrlOverride";

        [MenuItem(k_Local)]
        static void UseLocal() => EditorPrefs.DeleteKey(k_Key);

        [MenuItem(k_Asset)]
        static void UseAsset() => EditorPrefs.SetString(k_Key, "asset");

        [MenuItem(k_Local, true)]
        static bool ValidateLocal()
        {
            Menu.SetChecked(k_Local, EditorPrefs.GetString(k_Key, string.Empty) != "asset");
            return true;
        }

        [MenuItem(k_Asset, true)]
        static bool ValidateAsset()
        {
            Menu.SetChecked(k_Asset, EditorPrefs.GetString(k_Key, string.Empty) == "asset");
            return true;
        }
    }
}
