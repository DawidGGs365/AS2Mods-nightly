#if !PACK
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace TabletExt
{
    /// <summary>
    /// TabletExt: drop-in framework for new tablet apps. With no app registered it only makes the tablet's
    /// app bar scrollable (on by default), so installing it is always safe. Start-up lives in Setup.cs.
    /// </summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public partial class Plugin : BasePlugin
    {
        public override void Load()
        {
            Init(Config, base.Log, "General");
            new Harmony(MyPluginInfo.PLUGIN_GUID).PatchAll();
            Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded.");
        }
    }
}
#endif
