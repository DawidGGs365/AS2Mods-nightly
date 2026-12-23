using BepInEx.Configuration;
using BepInEx.Logging;
using Il2CppInterop.Runtime.Injection;

namespace UnofficialUpdate.TabletExt
{
    /// <summary>
    /// Built-in tablet framework: new tablet apps (<see cref="TabletApps"/>) and a scrollable app bar. With a standalone
    /// TabletExt.dll installed, <see cref="TabBridge"/> hands the plugin's apps to it instead.
    /// </summary>
    internal static class Module
    {
        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<bool> ScrollAppBar = null!;

        internal static void Init(ConfigFile cfg, string section)
        {
            ScrollAppBar = cfg.Bind(section, "ScrollableAppBar", true,
                "Make the tablet's app bar scroll with the mouse wheel, so any number of apps fits. " +
                "Ignored while a standalone TabletExt.dll is installed: its own setting applies.");
            if (TabBridge.TryAttach()) return;   // the standalone draws the apps: no window / app-bar components needed here
            ClassInjector.RegisterTypeInIl2Cpp<AppWindow>();
            ClassInjector.RegisterTypeInIl2Cpp<AppBarSync>();
        }
    }
}
