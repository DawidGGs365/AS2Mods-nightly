using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace EncyclopediaUnlocker
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public class Plugin : BasePlugin
    {
        internal static new ManualLogSource Log = null!;

        public override void Load()
        {
            Log = base.Log;
            Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME} v{MyPluginInfo.PLUGIN_VERSION} loaded.");

            try
            {
                // BasePlugin.AddComponent<T>() adds the component into BepInEx's own
                // persistent manager GameObject, which is already alive and stable
                // before any plugin loads. This is the documented way to hook a
                // per-frame Update() loop in BepInEx 6 IL2CPP - no manual GameObject
                // creation or scene-load timing games needed.
                var listener = AddComponent<HotkeyListener>();
                Log.LogInfo($"HotkeyListener added via AddComponent<T>(): {(listener != null ? "success" : "FAILED - null")}");
            }
            catch (Exception ex)
            {
                Log.LogError("Failed to add HotkeyListener: " + ex);
            }
        }

        /// <summary>
        /// Finds all encyclopedia-eligible PopUps and marks them as already used,
        /// using the game's own PopUpManager API so save data / achievements stay consistent.
        /// </summary>
        public static void UnlockAllEntries()
        {
            var popUpSystem = UnityEngine.Object.FindObjectOfType<PopUpSystem>();
            var popUpManager = UnityEngine.Object.FindObjectOfType<PopUpManager>();

            if (popUpSystem == null)
            {
                Log.LogWarning("PopUpSystem not found in the current scene.");
                return;
            }

            if (popUpManager == null)
            {
                Log.LogWarning("PopUpManager not found in the current scene.");
                return;
            }

            var allPopUps = popUpSystem.PopUps;
            if (allPopUps == null)
            {
                Log.LogWarning("PopUpSystem.PopUps is null — system may not be initialized yet. Try again after loading a save.");
                return;
            }

            // IL2CPP interop needs an IL2CPP-side List<int>, not a managed one
            var indexes = new Il2CppSystem.Collections.Generic.List<int>();
            int unlockedCount = 0;

            for (int i = 0; i < allPopUps.Count; i++)
            {
                var popUp = allPopUps[i];
                if (popUp == null)
                    continue;

                if (popUp.ShouldBeInEncyclopedia && !popUp.AlreadyUsed)
                {
                    indexes.Add(i);
                    unlockedCount++;
                }
            }

            if (unlockedCount == 0)
            {
                Log.LogInfo("No new encyclopedia entries to unlock (everything already unlocked, or none found).");
                return;
            }

            // IL2CPP doesn't implicitly convert List<int> to its IEnumerable<int> interface —
            // it needs an explicit interop cast
            popUpManager.MarkAlreadyUsedPopups(
                indexes.Cast<Il2CppSystem.Collections.Generic.IEnumerable<int>>());

            // Nudge any listening UI (e.g. EncyclopediaEntryButtonController) to refresh
            popUpManager.OnProgressChanged?.Invoke();

            Log.LogInfo($"Unlocked {unlockedCount} encyclopedia entries.");
        }
    }

    /// <summary>
    /// Simple MonoBehaviour that listens for a hotkey press each frame.
    /// Added via Plugin.AddComponent&lt;HotkeyListener&gt;() into BepInEx's persistent
    /// manager object - IL2CPP registration is handled automatically by AddComponent.
    /// </summary>
    public class HotkeyListener : MonoBehaviour
    {
        // Change this to whatever key you prefer
        private static readonly KeyCode UnlockKey = KeyCode.F9;

        // Only a key check per frame. (Earlier debug builds wrote a heartbeat to a log file every 3 s from Update.)
        private void Update()
        {
            if (!Input.GetKeyDown(UnlockKey)) return;
            Plugin.Log.LogInfo($"[{UnlockKey}] pressed — unlocking all encyclopedia entries.");
            try { Plugin.UnlockAllEntries(); }
            catch (Exception ex) { Plugin.Log.LogError("Unlocking failed: " + ex); }
        }

        public HotkeyListener(IntPtr ptr) : base(ptr) { }
    }
}
