using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>Worker Extensions: training buttons, focus orders, dog walks, van unloading, adoptions and breakthrough help.</summary>
    internal static class Module
    {
        /// <summary>Stable ID of this module (tablet app / Harmony instance).</summary>
        internal const string Id = "com.dawidggs.workerext";
        internal const string Name = "Worker Extensions";

        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> FocusEnabled = null!;
        internal static ConfigEntry<bool> WalksEnabled = null!;
        internal static ConfigEntry<bool> UnloadEnabled = null!;
        internal static ConfigEntry<bool> AdoptionsEnabled = null!;
        internal static ConfigEntry<bool> HelpBreakthroughs = null!;

        /// <summary>Binds the settings into <paramref name="section"/>, adds the Mods-tab rows to <paramref name="page"/> and starts the worker runner.</summary>
        internal static void Init(BasePlugin host, ModPage page, string section)
        {
            var cfg = host.Config;
            Enabled = cfg.Bind(section, "Enabled", true, "Show the Train buttons next to hired workers' skills.");
            FocusEnabled = cfg.Bind(section, "FocusInChat", true, "Add \"Focus on one task\" to the worker chat: the worker does only the chosen work until the end of the work day.");
            WalksEnabled = cfg.Bind(section, "DogWalks", true, "Workers sometimes take a dog from the shelter out for a walk, like volunteers do.");
            UnloadEnabled = cfg.Bind(section, "UnloadVans", true, "Workers take rescued animals out of the vans and put them in a free cage of the right kind.");
            AdoptionsEnabled = cfg.Bind(section, "Adoptions", true, "Workers invite adopters who are waiting for a specific dog or cat, show them around and hand the animal over.");
            HelpBreakthroughs = cfg.Bind(section, "HelpBreakthroughs", true, "Workers help animals with simple breakthroughs (talking, time together, ball, laser, teaching commands): up to 3 short sessions a day, at most 30 in-game minutes per animal.");

            host.AddComponent<NpcTools.Runner>();

            page.Toggle("Train buttons in the Workers window", Enabled)
                .Toggle("Focus orders in the worker chat", FocusEnabled)
                .Toggle("Workers take dogs for walks", WalksEnabled)
                .Toggle("Workers unload rescued animals from vans", UnloadEnabled)
                .Toggle("Workers handle adoptions", AdoptionsEnabled)
                .Toggle("Workers help with breakthroughs", HelpBreakthroughs);
        }
    }
}
