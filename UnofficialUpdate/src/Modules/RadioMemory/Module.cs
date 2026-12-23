using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate.RadioMemory
{
    /// <summary>Radio Memory: the radio comes back on the last station you listened to (kept in the save, see <see cref="SaveEntry"/>).</summary>
    internal static class Module
    {
        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<bool> Enabled = null!;

        internal static void Init(BasePlugin host, ModPage page, string section)
        {
            Enabled = host.Config.Bind(section, "Enabled", true,
                "Tune the radio back to the last station you listened to when a save loads.");
            page.Toggle("Remember radio station", Enabled);
        }
    }
}
