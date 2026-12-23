using System.IO;
using System.Linq;
using NativeModUI;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;

namespace ExampleMod
{
    public enum Difficulty { Relaxed, Normal, Hardcore }

    /// <summary>Shows every row type of NativeModUI. Not meant to be shipped.</summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(NativeModUI.Plugin.Guid)]   // hard dependency: load after the framework
    public class ExamplePlugin : BasePlugin
    {
        public override void Load()
        {
            // 1) Normal BepInEx config entries - the Mods tab reads/writes these on Apply.
            var enabled = Config.Bind("General", "Enabled", true, "Master switch.");
            var speed = Config.Bind("General", "Speed", 1.5f, "Speed multiplier.");
            var count = Config.Bind("General", "Count", 3, "How many.");
            var mode = Config.Bind("General", "Mode", Difficulty.Normal, "Difficulty.");
            var name = Config.Bind("General", "Name", "Shelter", "Display name.");

            // 2) Describe the section. Do this in Load() so it exists before any settings menu is created.
            ModSettings.Register(MyPluginInfo.PLUGIN_GUID, "Example Mod")
                .Toggle("Enabled", enabled)
                .Slider("Speed", speed, 0.5f, 5f, step: 0.5f, format: "0.0x")
                .Slider("Count", count, 1, 10)
                .Dropdown("Mode", mode)
                .Header("Advanced")
                .Text("Name", name, validate: s =>
                    s.Length == 0 ? "can't be empty" :
                    s.Any(c => Path.GetInvalidFileNameChars().Contains(c)) ? "invalid character" : null)
                .Button("Say hello", "Hello", () =>
                {
                    Log.LogInfo($"Hello from {name.Value}!");
                    return "logged";
                });
        }
    }
}
