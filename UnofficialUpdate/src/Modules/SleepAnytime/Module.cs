using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate.SleepAnytime
{
    /// <summary>Sleep Anytime (optional, off by default): go to bed at any hour (see <see cref="UnlockBed"/>).</summary>
    internal static class Module
    {
        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<bool> Enabled = null!;

        internal static void Init(BasePlugin host, ModPage page, string section)
        {
            Enabled = host.Config.Bind(section, "SleepAnytime", false, "Go to bed at any hour, not only from 6 PM.");
            page.Toggle("Sleep at any hour", Enabled);
        }
    }
}
