using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate.RealtimeScale
{
    /// <summary>Real-time clock: 1 in-game minute = 1 real minute (see <see cref="TimePatches"/>). Off by default.</summary>
    internal static class Module
    {
        internal const float RealtimeScale = 1f / 60f;

        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<bool> RealtimeClock = null!;

        internal static void Init(BasePlugin host, ModPage page, string section)
        {
            RealtimeClock = host.Config.Bind(section, "RealtimeClock", false,
                "In-game time passes at real speed: 1 in-game minute = 1 real minute.");
            RealtimeClock.SettingChanged += (_, _) => TimePatches.ApplyToLive();
            page.Toggle("Real-time clock (1 game minute = 1 real minute)", RealtimeClock);
        }
    }
}
