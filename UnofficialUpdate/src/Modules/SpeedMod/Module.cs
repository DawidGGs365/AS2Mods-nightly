using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate.SpeedMod
{
    /// <summary>Speed Mod: scales the player's walking and sprinting speed (see <see cref="MovePatches"/>).</summary>
    internal static class Module
    {
        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<float> Multiplier = null!;

        internal static void Init(BasePlugin host, ModPage page, string section)
        {
            Enabled = host.Config.Bind(section, "Enabled", true, "Scale the player's movement speed.");
            Multiplier = host.Config.Bind(section, "SpeedMultiplier", 2f,
                new ConfigDescription("Player speed multiplier (walking and sprinting).", new AcceptableValueRange<float>(0.5f, 5f)));

            page.Toggle("Faster player movement", Enabled)
                .Slider("Player speed", Multiplier, 0.5f, 5f, 0.05f, "0.00x");
        }
    }
}
