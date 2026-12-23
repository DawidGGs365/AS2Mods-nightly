using BepInEx.Logging;

namespace UnofficialUpdate.NativeModUI
{
    /// <summary>
    /// Built-in settings framework: adds a "Mods" tab to the game's Settings menu for every page registered via
    /// <see cref="ModSettings"/>. When a standalone NativeModUI.dll is also installed (other mods ship against it),
    /// <see cref="NatUiBridge"/> hands the plugin's pages to it instead, so there is only ever one Mods tab.
    /// </summary>
    internal static class Module
    {
        /// <summary>Plugin GUID of the standalone NativeModUI.dll, used to find it at run time.</summary>
        internal const string StandaloneGuid = "com.dawidggs.nativemodui";

        internal static ModLog Log => Plugin.SharedLog;
    }
}
