#if !PACK
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace NoDisconnectWindow;

/// <summary>Standalone plugin; start-up lives in Setup.cs, shared with the Unofficial Update pack.</summary>
[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public partial class Plugin : BasePlugin
{
    public override void Load()
    {
        Init(this);
        new Harmony(MyPluginInfo.PLUGIN_GUID).PatchAll();
        Log.LogInfo($"{MyPluginInfo.PLUGIN_GUID} v{MyPluginInfo.PLUGIN_VERSION} loaded. False 'connection lost' windows are suppressed while hosting; real disconnects still show.");
    }
}
#endif
