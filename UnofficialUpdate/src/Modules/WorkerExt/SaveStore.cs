using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// Worker Extensions' state (today's walk rolls, gadgets bought today, adoption invitations, breakthrough sessions) lives
    /// inside the save file, so every save has its own and it travels with it. Each feature keeps its short text format and
    /// reads/writes it here; the whole store is one extra string in SaveData.UnlockedPadlocks, the same inert slot Realistic
    /// Bank uses ("WorkerExt|1|walks:&lt;base64&gt;|owned:...").
    ///
    /// Game internals: PadlockManager.CollectData rebuilds SaveData.UnlockedPadlocks on every save, and
    /// PadlockManager.Initialize(SaveData) only ever calls UnlockedPadlocks.Contains(padlockGuid) on it, so one more entry
    /// is ignored by the game (and by the game without the mod).
    /// </summary>
    internal static class SaveStore
    {
        private const string Prefix = "WorkerExt|1|";
        private static readonly Dictionary<string, string> Data = new();

        internal static string? Get(string key) => Data.TryGetValue(key, out var v) ? v : null;
        internal static void Set(string key, string value) => Data[key] = value;

        private static string Encode()
        {
            var sb = new StringBuilder(Prefix);
            bool first = true;
            foreach (var kv in Data)
            {
                if (!first) sb.Append('|');
                first = false;
                sb.Append(kv.Key).Append(':').Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(kv.Value)));
            }
            return sb.ToString();
        }

        private static bool Decode(string? entry)
        {
            if (entry == null || !entry.StartsWith(Prefix, StringComparison.Ordinal)) return false;
            foreach (var part in entry.Substring(Prefix.Length).Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = part.IndexOf(':');
                if (colon <= 0) continue;
                try { Data[part[..colon]] = Encoding.UTF8.GetString(Convert.FromBase64String(part[(colon + 1)..])); }
                catch (FormatException) { Module.Log.LogWarning($"Saved {part[..colon]} state is damaged, starting it fresh."); }
            }
            return true;
        }

        [HarmonyPatch(typeof(PadlockManager))]
        private static class Hooks
        {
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
                    if (Data.Count > 0) list.Add(Encode());
                }
                catch (Exception e) { Module.Log.LogError("Writing worker state to the save failed: " + e); }
            }

            [HarmonyPrefix, HarmonyPatch(nameof(PadlockManager.Initialize))]
            private static void Initialize_Prefix(SaveData save)
            {
                try
                {
                    Data.Clear();
                    var list = save?.UnlockedPadlocks;
                    if (list != null)
                        for (int i = 0; i < list.Count; i++)
                            if (Decode(list[i])) break;
                }
                catch (Exception e) { Module.Log.LogError("Reading worker state from the save failed, starting fresh: " + e); }
                // Everything cached from the previous save is read again from this one.
                Walks.ReloadSaved();
                NpcTools.ReloadSaved();
                Adoptions.ReloadSaved();
                Breakthroughs.ReloadSaved();
            }
        }
    }
}
