using BepInEx.Configuration;
using BepInEx.Logging;
using Il2CppInterop.Runtime.Injection;

#pragma warning disable CS0109   // "new" hides BasePlugin.Log in the standalone build; the Unofficial Update build has no base class

namespace TabletExt
{
    /// <summary>Start-up shared by the standalone plugin (Plugin.cs) and the Unofficial Update pack, which embeds the framework.</summary>
    public partial class Plugin
    {
        public const string Guid = MyPluginInfo.PLUGIN_GUID;
        public const string Version = MyPluginInfo.PLUGIN_VERSION;

        internal static new ManualLogSource Log = null!;
        internal static ConfigEntry<bool> ScrollAppBar = null!;

        internal static void Init(ConfigFile cfg, ManualLogSource log, string section)
        {
            Log = log;
            ScrollAppBar = cfg.Bind(section, "ScrollableAppBar", true,
                "Make the tablet's app bar scroll with the mouse wheel, so any number of apps fits.");
            ClassInjector.RegisterTypeInIl2Cpp<AppWindow>();
            ClassInjector.RegisterTypeInIl2Cpp<AppBarSync>();
        }
    }
}
