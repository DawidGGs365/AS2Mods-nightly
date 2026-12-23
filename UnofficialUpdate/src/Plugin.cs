using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate
{
    /// <summary>
    /// Unofficial Update: Worker Extensions, Realistic Bank, Pet Dispensers, Speed Mod, the real-time clock, Bug Fixes (with the
    /// nosework preview), No Disconnect Window, the pet tag countdown, Autosave Tools, Radio Memory, Pet Clothing and
    /// (optional) Sleep Anytime in one plugin, on the built-in NativeModUI (settings) and TabletExt (tablet apps) frameworks.
    /// Every module lives in src/Modules/&lt;Name&gt; as namespace UnofficialUpdate.&lt;Name&gt;, with a static Module class that is
    /// started here; its Harmony patches are applied below with the rest of the assembly.
    /// </summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    // The frameworks may also be installed standalone, because mods outside Unofficial Update use them. Those load first; the plugin
    // then hands its settings pages (NativeModUI.NatUiBridge) and tablet apps (TabletExt.TabBridge) to them, so the game
    // gets one Mods tab and one tablet framework instead of two.
    [BepInDependency(NativeModUI.Module.StandaloneGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(TabletExt.TabBridge.StandaloneGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BasePlugin
    {
        /// <summary>The plugin's log for the shared helpers (Shared/), set first thing in <see cref="Load"/>.</summary>
        internal static ModLog SharedLog = null!;

        public override void Load()
        {
            var verbose = Config.Bind("Logging", "Verbose", false, "Write the mod's messages, warnings and errors to the BepInEx log.");
            SharedLog = new ModLog(Log, verbose);

            // Frameworks first: the modules register their settings and tablet app with them.
            TabletExt.Module.Init(Config, "Tablet");

            // Modules. Pet Dispensers and No Disconnect Window are patches only: nothing to start, Harmony applies them below.
            var page = ModSettings.Register(MyPluginInfo.PLUGIN_GUID, "Extras");   // one section, no sub-headers
            Start("Workers", () => WorkerExt.Module.Init(this, page, "Workers"));
            Start("Bank", () => RealisticBank.Module.Init(this, page, "Bank"));
            Start("Movement", () => SpeedMod.Module.Init(this, page, "Movement"));
            Start("Clock", () => RealtimeScale.Module.Init(this, page, "Clock"));
            Start("Saving", () => AutosaveTools.Module.Init(this, page, "Saving"));
            Start("Radio", () => RadioMemory.Module.Init(this, page, "Radio"));
            Start("Pet clothing", () => PetClothing.Module.Init(this, page, "Pets"));
            Start("Tag countdown", () => TagCountdownFix.Module.Init(this, page, "Pets"));
            Start("Sleep", () => SleepAnytime.Module.Init(this, page, "Sleep"));   // optional: off unless the player turns it on
            Start("Bug fixes", () => BugFixes.Module.Init(this));

            // One Mods tab: with a standalone NativeModUI installed, the plugin's rows go into its tab.
            try { NatUiBridge.TryForward(); }
            catch (Exception e) { SharedLog.LogError("Couldn't add the settings to the Mods tab of NativeModUI.dll, showing them in the plugin's own tab: " + e.Message); }

            // Patch class by class: one broken patch (e.g. after a game update) disables only its own feature.
            var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                try { harmony.CreateClassProcessor(type).Patch(); }
                catch (Exception e) { SharedLog.LogError($"Patch {type.FullName} failed: {e.InnerException?.Message ?? e.Message}"); }
            }

            string version = "?";
            try { version = BuildInfo.versionFull; } catch (Exception e) { SharedLog.LogWarning("Couldn't read the game version: " + e.Message); }
            SharedLog.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded. Game version for lobbies: {version}");
        }

        private void Start(string module, Action init)
        {
            try { init(); }
            catch (Exception e) { SharedLog.LogError($"{module} failed to start: {e}"); }
        }
    }
}
