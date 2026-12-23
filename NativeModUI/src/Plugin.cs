#if !PACK
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace NativeModUI
{
    /// <summary>Framework plugin: adds a "Mods" tab to the game's Settings menu for every mod registered via <see cref="ModSettings"/>.</summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public partial class Plugin : BasePlugin
    {
        public override void Load()
        {
            Init(base.Log);
            new Harmony(MyPluginInfo.PLUGIN_GUID).PatchAll(typeof(MenuInjector));
            Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded.");
        }
    }
}
#endif
