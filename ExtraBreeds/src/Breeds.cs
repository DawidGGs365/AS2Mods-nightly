using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ExtraBreeds
{
    /// <summary>Builds the breed clones and puts them everywhere the game lists its base breed.</summary>
    internal static class Breeds
    {
        private static bool _built, _busy;
        private static readonly Dictionary<IntPtr, PetBreed> AliasOf = new();   // our breed -> vanilla base
        private static readonly Dictionary<string, BreedDef> ByGuid = new();
        private static readonly HashSet<IntPtr> Patched = new();                // containers already handled

        // ================================================================ lookups

        /// <summary>Vanilla base breed for one of ours, else the breed itself.</summary>
        internal static PetBreed? Alias(PetBreed? breed)
        {
            if (breed == null || AliasOf.Count == 0) return breed;
            return AliasOf.TryGetValue(breed.Pointer, out var b) ? b : breed;
        }

        internal static BreedDef? FindByGuid(string? guid)
            => guid != null && ByGuid.TryGetValue(guid, out var d) ? d : null;

        // ================================================================ build

        /// <summary>Clones the breeds (once) and adds them to every loaded list that has their base. Safe to call often.</summary>
        internal static void Ensure()
        {
            // Cloning a breed makes the game set up its databases again (DatabasesManager.CustomAwake), which
            // calls back in here: without this guard that recursed forever and froze the game.
            if (_busy) return;
            _busy = true;
            try
            {
                if (!_built && !Build()) return;
                InjectLists();
            }
            catch (Exception e) { Plugin.Log.LogError("Breed setup failed: " + e); _built = true; }
            finally { _busy = false; }
        }

        private static bool Build()
        {
            var dbs = Resources.FindObjectsOfTypeAll<PetBreedDatabase>();
            PetBreedDatabase? main = null;
            foreach (var db in dbs)
                if (db.Entries != null && (main == null || db.Entries.Count > main.Entries.Count)) main = db;
            if (main == null || main.Entries.Count == 0) return false; // too early

            foreach (var d in BreedDefs.All)
            {
                main.Entries.TryGetValue(d.BaseAdultGuid, out var baseAdult);
                main.Entries.TryGetValue(d.BasePuppyGuid, out var basePuppy);
                if (baseAdult == null || basePuppy == null) { Plugin.Log.LogError($"{d.Id}: base breed not found, skipped."); continue; }
                d.BaseAdult = baseAdult; d.BasePuppy = basePuppy;
                d.Adult = CloneBreed(baseAdult, d, d.AdultGuid, d.NameEn, puppy: false);
                d.Puppy = CloneBreed(basePuppy, d, d.PuppyGuid, "Puppy " + d.NameEn, puppy: true);
                d.Puppy.OlderVersion = d.Adult;
                if (baseAdult.OlderVersion != null) d.Adult.OlderVersion = baseAdult.OlderVersion;

                AliasOf[d.Adult.Pointer] = baseAdult;
                AliasOf[d.Puppy.Pointer] = basePuppy;
                ByGuid[d.AdultGuid] = d;
                ByGuid[d.PuppyGuid] = d;
            }
            Terms.Register(BreedDefs.All);
            _built = true;
            return true;
        }

        private static PetBreed CloneBreed(PetBreed src, BreedDef d, string guid, string name, bool puppy)
        {
            var b = Object.Instantiate(src);
            b.name = name;
            b.hideFlags = HideFlags.DontUnloadUnusedAsset;
            b.Guid = guid;

            var n = b.Name; n.mTerm = d.NameTerm; b.Name = n;
            if (!puppy) { var desc = b.Description; desc.mTerm = d.DescTerm; b.Description = desc; }

            var srcInfo = src._petInitializationInfoReference;
            if (srcInfo != null) b._petInitializationInfoReference = CloneInitInfo(srcInfo, d, name);
            return b;
        }

        private static PetInitializationInfo CloneInitInfo(PetInitializationInfo src, BreedDef d, string name)
        {
            var info = Object.Instantiate(src);
            info.name = name + " Init Info";
            info.hideFlags = HideFlags.DontUnloadUnusedAsset;

            // Coats: keep only the chosen texture sets of the base breed.
            var sets = info.TextureSets?.items;
            if (sets != null)
            {
                for (int i = sets.Count - 1; i >= 0; i--)
                {
                    var mat = sets[i]?.item;
                    string mn = mat != null ? mat.name.Trim() : "";
                    char letter = mn.Length > 0 ? char.ToUpperInvariant(mn[mn.Length - 1]) : '?';
                    bool keep = mn.Length > 1 && mn[mn.Length - 2] == ' ' && Array.IndexOf(d.Coats, letter) >= 0;
                    if (!keep) sets.RemoveAt(i);
                }
                if (sets.Count == 0) Plugin.Log.LogError($"{name}: no coats left, pets will look wrong. Check the coat letters.");
            }

            // Eyes: blue eyes and odd eyes are more common.
            var eyes = info.eyeMaterials?.items;
            if (eyes != null && d.BlueEyeWeight != 1f)
            {
                foreach (var e in eyes)
                {
                    if (e?.item == null) continue;
                    bool blue = e.item.name.IndexOf("blue", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (blue) e.weight *= d.BlueEyeWeight;
                }
            }
            info._heterochromyProbability = Mathf.Min(0.5f, info._heterochromyProbability * d.HeterochromiaMultiplier);
            return info;
        }

        // ================================================================ lists

        private static void InjectLists()
        {
            foreach (var db in Resources.FindObjectsOfTypeAll<PetBreedDatabase>()) AddToDatabase(db);

            foreach (var pl in Resources.FindObjectsOfTypeAll<PetList>())
            {
                if (!Patched.Add(pl.Pointer)) continue;
                AddWeighted(pl._dogBreeds, pl.name + " dogs"); AddWeighted(pl._puppyBreeds, pl.name + " puppies");
            }
            foreach (var p in Resources.FindObjectsOfTypeAll<PetGenerationParameters>())
                if (Patched.Add(p.Pointer)) AddWeighted(p.PossibleBreeds, p.name);
        }

        private static void AddToDatabase(PetBreedDatabase db)
        {
            if (db.Entries == null || db.EntryList == null) return;
            foreach (var d in BreedDefs.All)
            {
                if (d.Adult == null || d.Puppy == null) continue;
                if (!db.Entries.ContainsKey(d.BaseAdultGuid) || db.Entries.ContainsKey(d.AdultGuid)) continue;
                foreach (var b in new[] { d.Adult, d.Puppy })
                {
                    db.EntryList.Add(b);
                    db.GuidsList?.Add(b.Guid);
                    db.Entries.Add(b.Guid, b);
                }
            }
        }

        /// <summary>
        /// Adds our breeds to a weighted breed list wherever their base is. Weight = the most common breed's weight
        /// in that list times <see cref="BreedDef.Popularity"/> (never below the base breed's own weight).
        /// </summary>
        internal static void AddWeighted(WeightedList<PetBreed>? list, string what = "")
        {
            var items = list?.items;
            if (items == null) return;
            float max = 0f;
            foreach (var it in items) if (it?.item != null && it.weight > max) max = it.weight;
            var add = new List<(PetBreed, float)>();
            foreach (var it in items)
            {
                if (it?.item == null) continue;
                var ours = OursFor(it.item);
                if (ours == null || Contains(items, ours)) continue;
                var d = FindByGuid(ours.Guid);
                float w = Math.Max(it.weight, max * (d?.Popularity ?? 1f));
                add.Add((ours, w));
            }
            foreach (var (b, w) in add) list!.AddItem(b, w);
        }

        /// <summary>Adds our breeds to a plain breed list wherever their base is.</summary>
        internal static void AddPlain(Il2CppSystem.Collections.Generic.List<PetBreed>? list)
        {
            if (list == null) return;
            var add = new List<PetBreed>();
            foreach (var b in list)
            {
                var ours = b != null ? OursFor(b) : null;
                if (ours != null && !list.Contains(ours)) add.Add(ours);
            }
            foreach (var b in add) list.Add(b);
        }

        /// <summary>Our breed whose base is <paramref name="b"/>, if any.</summary>
        private static PetBreed? OursFor(PetBreed b)
        {
            var p = b.Pointer;
            foreach (var d in BreedDefs.All)
            {
                if (d.BaseAdult != null && d.BaseAdult.Pointer == p) return d.Adult;
                if (d.BasePuppy != null && d.BasePuppy.Pointer == p) return d.Puppy;
            }
            return null;
        }

        private static bool Contains(Il2CppSystem.Collections.Generic.List<WeightedListItem<PetBreed>> items, PetBreed b)
        {
            foreach (var it in items) if (it?.item != null && it.item.Pointer == b.Pointer) return true;
            return false;
        }

        /// <summary>Runs <paramref name="fix"/> once per container object.</summary>
        internal static void Once(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase obj, Action fix)
        {
            if (!_built || !Patched.Add(obj.Pointer)) return;
            try { fix(); } catch (Exception e) { Plugin.Log.LogError("List fix failed: " + e); }
        }
    }
}
