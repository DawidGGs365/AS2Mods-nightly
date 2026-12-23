using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate.TagCountdownFix
{
    /// <summary>Game of tag countdown UI fix (experimental): starts at 3 seconds instead of 6, so it is shown the whole time (see <see cref="TagPatch"/>).</summary>
    internal static class Module
    {
        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<bool> Enabled = null!;

        internal static void Init(BasePlugin host, ModPage page, string section)
        {
            Enabled = host.Config.Bind(section, "FixTagCountdown", false, "Experimental. The game of tag starts a 6-second countdown but only shows 3, 2, 1, so the first 3 seconds pass silently. This starts it at 3 seconds instead.");
            page.Toggle("Try to fix game of tag countdown UI (experimental)", Enabled);
        }
    }
}
