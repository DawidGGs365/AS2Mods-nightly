using System;
using HarmonyLib;

namespace UnofficialUpdate.RadioMemory
{
    /// <summary>
    /// The remembered station is kept in each save: one extra string in SaveData.UnlockedPadlocks ("RadioMemory|1|&lt;name&gt;"),
    /// the inert slot Realistic Bank and Worker Extensions use too (PadlockManager.CollectData rebuilds the list on every save,
    /// PadlockManager.Initialize only calls Contains(padlockGuid) on it). A save without the entry keeps the game's own pick.
    /// </summary>
    [HarmonyPatch(typeof(PadlockManager))]
    internal static class SaveEntry
    {
        private const string Prefix = "RadioMemory|1|";

        /// <summary>The loaded save's station (empty: the game's own pick).</summary>
        internal static string Station = "";

        [HarmonyPostfix, HarmonyPatch(nameof(PadlockManager.CollectData))]
        private static void CollectData_Postfix(SaveData __result)
        {
            try
            {
                if (__result == null) return;
                __result.UnlockedPadlocks ??= new Il2CppSystem.Collections.Generic.List<string>();
                var list = __result.UnlockedPadlocks;
                for (int i = list.Count - 1; i >= 0; i--)
                    if (list[i] != null && list[i].StartsWith(Prefix, StringComparison.Ordinal)) list.RemoveAt(i);
                if (Station.Length > 0) list.Add(Prefix + Station);
            }
            catch (Exception e) { Module.Log.LogError("Writing the radio station to the save failed: " + e); }
        }

        [HarmonyPrefix, HarmonyPatch(nameof(PadlockManager.Initialize))]
        private static void Initialize_Prefix(SaveData save)
        {
            try
            {
                Station = "";
                var list = save?.UnlockedPadlocks;
                if (list != null)
                    for (int i = 0; i < list.Count; i++)
                        if (list[i] != null && list[i].StartsWith(Prefix, StringComparison.Ordinal)) { Station = list[i].Substring(Prefix.Length); break; }
                // The radio may have started before the save's data was read: tune it now.
                var radio = UnityEngine.Object.FindObjectOfType<Radio>();
                if (radio != null) RadioPatches.Restore(radio);
            }
            catch (Exception e) { Module.Log.LogError("Reading the radio station from the save failed: " + e); }
        }
    }
}
