using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using System;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace ExtraBreeds
{
    /// <summary>
    /// Adds new pet breeds built from vanilla ones: a clone of the base breed (adult + puppy) with its own GUID,
    /// name, coat selection, eye odds and body tweaks. Uses only the game's own models, animations and textures.
    /// </summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public class Plugin : BasePlugin
    {
        internal static new ManualLogSource Log = null!;

        public override void Load()
        {
            Log = base.Log;
            // Patching while the engine is still starting makes some game classes initialize (and read their data)
            // too early, which freezes the game on boot. Patch once the first scene is up instead.
            SceneManager.add_sceneLoaded((Action<Scene, LoadSceneMode>)OnSceneLoaded);
            Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded.");
        }

        private static bool _patched;

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!_patched)
            {
                _patched = true;
                try { new Harmony(MyPluginInfo.PLUGIN_GUID).PatchAll(); }
                catch (Exception e) { Log.LogError("Patching failed: " + e); }
            }
            Breeds.Ensure();
        }
    }
}
