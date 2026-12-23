using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using Mirror;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.PetClothing
{
    /// <summary>
    /// Keeps each pet's outfit in the save file ourselves and puts it back after a load.
    ///
    /// Why: the game's own per-pet field (PetSaveInfo.CustomizationData.Outfit, written by PetCustomizationSaveService and
    /// re-applied by CustomizationController.Initialize) does not bring the clothes back after a reload, so the outfit is
    /// also stored the way RadioMemory / WorkerExt do it: one extra string in SaveData.UnlockedPadlocks
    /// ("PetClothing|1|&lt;petId&gt;:&lt;base64&gt;|..."), an inert slot (PadlockManager.CollectData rebuilds the list on every save,
    /// PadlockManager.Initialize only calls Contains(padlockGuid) on it).
    ///
    /// Save: every pet in the scene is asked for its live outfit with CustomizationController.CollectData(new CustomizationData())
    /// (the same call the game's own save makes; the result is ClothWithMaterialID guid paths). A pet found without clothes
    /// is dropped from the store (it was undressed in the Photo Booth).
    /// Load: PadlockManager.Initialize(SaveData) reads the entries into <see cref="Pending"/>; <see cref="Runner"/> then waits
    /// for each pet to exist, gives the game a few seconds to apply its own copy, and if the pet is still naked calls
    /// CustomizationController.Initialize(CustomizationData) with the stored outfit (the game's own apply path). It checks
    /// again a few seconds later and retries if the clothes were removed meanwhile.
    /// </summary>
    internal static class OutfitStore
    {
        private const string Prefix = "PetClothing|1|";
        private const char GuidSep = '\u001f';     // between guids of one path
        private const char ListSep = '\u001e';     // between the cloth path and the material path
        private const float Grace = 4f;            // seconds a naked pet gets to receive the game's own copy first
        private const float Verify = 6f;           // seconds after our apply before we trust that it stuck
        private const int MaxAttempts = 8;
        private const float GiveUpAfter = 600f;    // pets that never show up (still in a van, ...) stop being waited for
        private const int MaxMisses = 3;           // saves a pet may be absent from before its entry is dropped

        /// <summary>The managed id of the thread BepInEx loaded the plugin on (Unity's main thread); the scene is only touched there.</summary>
        internal static int MainThread;

        private static readonly Dictionary<int, string> Store = new();    // pet id -> outfit text
        private static readonly Dictionary<int, int> Misses = new();      // pet id -> consecutive saves it was not in the scene
        private static readonly Dictionary<int, Job> Pending = new();     // pet id -> restore state (this load only)

        private sealed class Job
        {
            public float Since;          // when the entry was read
            public float FirstSeen = -1; // when the pet was first found
            public int Attempts;
            public float AppliedAt = -1;
        }

        // ------------------------------------------------------------ text format

        private static string Join(Il2CppSystem.Collections.Generic.List<string>? list)
        {
            if (list == null) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(GuidSep);
                sb.Append(list[i]);
            }
            return sb.ToString();
        }

        private static Il2CppSystem.Collections.Generic.List<string> Split(string text)
        {
            var list = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var g in text.Split(GuidSep, StringSplitOptions.RemoveEmptyEntries)) list.Add(g);
            return list;
        }

        /// <summary>The pet's live outfit as text, or null when it wears nothing.</summary>
        private static string? Encode(CustomizationController ctrl)
        {
            var outfit = ctrl.CollectData(new CustomizationData())?.Outfit;
            if (outfit == null || outfit.Count == 0) return null;
            var sb = new StringBuilder();
            for (int i = 0; i < outfit.Count; i++)
            {
                var item = outfit[i];
                if (item == null) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(Join(item.ClothGuidPath)).Append(ListSep).Append(Join(item.MaterialGuidPath));
            }
            return sb.Length == 0 ? null : sb.ToString();
        }

        private static CustomizationData? Decode(string text)
        {
            var outfit = new Il2CppSystem.Collections.Generic.List<ClothWithMaterialID>();
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split(ListSep);
                var cloth = Split(parts[0]);
                if (cloth.Count == 0) continue;
                outfit.Add(new ClothWithMaterialID(cloth, Split(parts.Length > 1 ? parts[1] : "")));
            }
            if (outfit.Count == 0) return null;
            var data = new CustomizationData();
            data.Outfit = outfit;
            return data;
        }

        // ------------------------------------------------------------ pets in the scene

        private static int IdOf(PetServiceLocator pet)
        {
            var info = pet.gameObject.GetComponentInChildren<PetBasicInfo>(true);
            return info != null ? info.NetworkPetID : -1;
        }

        private static CustomizationController? CtrlOf(PetServiceLocator pet) =>
            pet.gameObject.GetComponentInChildren<CustomizationController>(true);

        // ------------------------------------------------------------ save

        /// <summary>Writes the outfits of the pets that are in the scene into <see cref="Store"/> (main thread only).</summary>
        private static void Refresh()
        {
            var seen = new HashSet<int>();
            foreach (var pet in Object.FindObjectsOfType<PetServiceLocator>())
            {
                if (pet == null) continue;
                int id = IdOf(pet);
                var ctrl = CtrlOf(pet);
                if (id < 0 || ctrl == null) continue;
                seen.Add(id);
                Misses.Remove(id);
                if (Pending.ContainsKey(id)) continue;   // still being restored: what it wears now is not its outfit yet
                var text = Encode(ctrl);
                if (text != null) Store[id] = text; else Store.Remove(id);
            }
            if (seen.Count == 0) return;                 // scene not populated (loading): leave everything as it is
            foreach (var id in new List<int>(Store.Keys))
            {
                if (seen.Contains(id) || Pending.ContainsKey(id)) continue;
                Misses.TryGetValue(id, out int m);
                if (++m >= MaxMisses) { Store.Remove(id); Misses.Remove(id); } else Misses[id] = m;
            }
        }

        private static string EncodeAll()
        {
            var sb = new StringBuilder(Prefix);
            bool first = true;
            foreach (var kv in Store)
            {
                if (!first) sb.Append('|');
                first = false;
                sb.Append(kv.Key).Append(':').Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(kv.Value)));
            }
            return sb.ToString();
        }

        private static bool DecodeAll(string? entry)
        {
            if (entry == null || !entry.StartsWith(Prefix, StringComparison.Ordinal)) return false;
            foreach (var part in entry.Substring(Prefix.Length).Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = part.IndexOf(':');
                if (colon <= 0 || !int.TryParse(part[..colon], out int id)) continue;
                try { Store[id] = Encoding.UTF8.GetString(Convert.FromBase64String(part[(colon + 1)..])); }
                catch (FormatException) { Module.Log.LogWarning($"Saved outfit of pet {part[..colon]} is damaged, skipped."); }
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
                    if (__result == null || !Module.Enabled.Value) return;
                    if (NetworkServer.active && Environment.CurrentManagedThreadId == MainThread) Refresh();
                    __result.UnlockedPadlocks ??= new Il2CppSystem.Collections.Generic.List<string>();
                    var list = __result.UnlockedPadlocks;
                    for (int i = list.Count - 1; i >= 0; i--)
                        if (list[i] != null && list[i].StartsWith(Prefix, StringComparison.Ordinal)) list.RemoveAt(i);
                    if (Store.Count > 0) list.Add(EncodeAll());
                }
                catch (Exception e) { Module.Log.LogError("Writing pet outfits to the save failed: " + e); }
            }

            [HarmonyPrefix, HarmonyPatch(nameof(PadlockManager.Initialize))]
            private static void Initialize_Prefix(SaveData save)
            {
                try
                {
                    Store.Clear();
                    Misses.Clear();
                    Pending.Clear();
                    var list = save?.UnlockedPadlocks;
                    if (list != null)
                        for (int i = 0; i < list.Count; i++)
                            if (DecodeAll(list[i])) break;
                    foreach (var id in Store.Keys) Pending[id] = new Job { Since = Time.time };
                    if (Store.Count > 0) Module.Log.LogDebug($"{Store.Count} saved pet outfit(s) to restore.");
                }
                catch (Exception e) { Module.Log.LogError("Reading pet outfits from the save failed, starting fresh: " + e); }
            }
        }

        // ------------------------------------------------------------ load

        internal sealed class Runner : MonoBehaviour
        {
            public Runner(IntPtr ptr) : base(ptr) { }
            private float _next;

            private void Update()
            {
                if (Pending.Count == 0 || Time.time < _next) return;
                _next = Time.time + 1f;
                try { Restore(); }
                catch (Exception e) { Module.Log.LogError("Restoring pet outfits failed: " + e); }
            }
        }

        private static void Restore()
        {
            if (!Module.Enabled.Value || !NetworkServer.active) return;
            float now = Time.time;
            foreach (var pet in Object.FindObjectsOfType<PetServiceLocator>())
            {
                if (pet == null) continue;
                int id = IdOf(pet);
                if (id < 0 || !Pending.TryGetValue(id, out var job)) continue;
                var ctrl = CtrlOf(pet);
                if (ctrl == null) continue;
                if (job.FirstSeen < 0) job.FirstSeen = now;

                if (!ctrl.IsNaked())
                {
                    // Dressed: by the game's own copy, or by our apply once it has stayed on for a while.
                    if (job.AppliedAt >= 0 && now - job.AppliedAt < Verify) continue;
                    Pending.Remove(id);
                    continue;
                }
                if (job.AppliedAt < 0 && now - job.FirstSeen < Grace) continue;
                if (job.Attempts >= MaxAttempts)
                {
                    Module.Log.LogWarning($"Pet {id}: outfit could not be put back after {MaxAttempts} tries.");
                    Pending.Remove(id);
                    continue;
                }
                if (!Store.TryGetValue(id, out var text)) { Pending.Remove(id); continue; }
                var data = Decode(text);
                if (data == null) { Pending.Remove(id); continue; }
                job.Attempts++;
                job.AppliedAt = now;
                ctrl.Initialize(data);
                Module.Log.LogDebug($"Pet {id}: outfit put back (try {job.Attempts}).");
            }
            // Pets that never appeared (still in a van, adopted away, ...): stop waiting, keep their entry for the next save.
            foreach (var id in new List<int>(Pending.Keys))
                if (now - Pending[id].Since > GiveUpAfter) Pending.Remove(id);
        }
    }
}
