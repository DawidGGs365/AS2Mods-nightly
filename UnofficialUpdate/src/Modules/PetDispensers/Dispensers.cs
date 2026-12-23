using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.PetDispensers
{
    internal sealed class DispenserDef
    {
        public string Id = "";
        /// <summary>Stable item GUID: this is what save files store. Never change it.</summary>
        public string Guid = "";
        public string NameEn = "";
        public string DescEn = "";
        /// <summary>Keyword the base bowl's ItemData name must contain ("water" / "food").</summary>
        public string Kind = "";
        /// <summary>AS1 icon png in the assets folder.</summary>
        public string Icon = "";
        /// <summary>AS1 prefab BoxCollider (root space).</summary>
        public Vector3 ColliderCenter, ColliderSize;

        public ItemData? Base;
        public ItemData? Data;
        public ShopItem? Shop;
        public GameObject? Clone;
        public IntPtr CloneSource;
        public ServiceLocator? CloneLocator;   // cached: the Prefab getter is hit on every item lookup

        public string NameTerm => "PetDispensers/" + Id;
        public string DescTerm => "PetDispensers/" + Id + "/Info";
    }

    internal static class Dispensers
    {
        /// <summary>Tank holds this many bowls' worth (AS1 tanks held roughly 4-5 bowls).</summary>
        internal const float CapacityMultiplier = 4f;
        private const float PriceMultiplier = 3.5f;

        internal static readonly DispenserDef[] Defs =
        {
            new DispenserDef
            {
                Id = "WaterDispenser",
                Guid = "dawidggs-petdispensers-water-0001",
                NameEn = "Automatic Water Dispenser",
                DescEn = "The automatic water dispenser from the first shelter: a bowl with a big built-in water tank. Holds about four bowls' worth of water, so your pets stay hydrated for much longer between refills. Refill it with water bottles, just like a normal bowl.",
                Kind = "water",
                Icon = "icon_water",
                ColliderCenter = new Vector3(-0.0027f, 0.1444f, -0.1585f),
                ColliderSize = new Vector3(0.2737f, 0.2824f, 0.2502f),
            },
            new DispenserDef
            {
                Id = "FoodDispenser",
                Guid = "dawidggs-petdispensers-food-0001",
                NameEn = "Automatic Food Dispenser",
                DescEn = "The automatic food dispenser from the first shelter: a bowl with a big built-in food hopper. Holds about four bowls' worth of food, so your pets stay fed for much longer between refills. Refill it with any food, just like a normal bowl.",
                Kind = "food",
                Icon = "icon_food",
                ColliderCenter = new Vector3(0.0041f, 0.1523f, -0.1502f),
                ColliderSize = new Vector3(0.3598f, 0.2984f, 0.2641f),
            },
        };

        private static bool _registered;
        private static GameObject? _holder;

        internal static DispenserDef? Find(ItemData? data)
        {
            if (data == null) return null;
            var p = data.Pointer;
            foreach (var d in Defs) if (d.Data != null && d.Data.Pointer == p) return d;
            return null;
        }

        // ================================================================ registration

        internal static void EnsureRegistered()
        {
            if (_registered) return;
            try
            {
                var itemDb = Resources.FindObjectsOfTypeAll<ItemDataDatabase>()
                    .Where(db => db.EntryList != null)
                    .OrderByDescending(db => db.EntryList.Count)
                    .FirstOrDefault();
                if (itemDb == null || itemDb.EntryList.Count == 0) return; // too early, try again later

                var items = new List<ItemData>();
                foreach (var it in itemDb.EntryList) if (it != null) items.Add(it);

                LogCandidates(items);

                foreach (var d in Defs)
                {
                    d.Base = PickBase(items, d.Kind);
                    if (d.Base == null) { Module.Log.LogError($"{d.Id}: no vanilla {d.Kind} bowl found, dispenser not added."); continue; }
                    Build(d);
                    AddToItemDb(itemDb, d);
                }

                var shopDbs = Resources.FindObjectsOfTypeAll<ShopItemDatabase>();
                foreach (var d in Defs)
                {
                    if (d.Shop == null || d.Base?.ShopItem == null) continue;
                    foreach (var sdb in shopDbs) AddToShopDb(sdb, d);
                }

                Terms.Register(Defs);
                _registered = true;
            }
            catch (Exception e)
            {
                _registered = true; // don't spam
                Module.Log.LogError("Registration failed: " + e);
            }
        }

        private static void LogCandidates(List<ItemData> items)
        {
            foreach (var it in items)
            {
                var n = it.name.ToLowerInvariant();
                if (n.Contains("bowl") || n.Contains("bottle") || n.Contains("food") || n.Contains("dispens"))
                    Module.Log.LogDebug($"  item '{it.name}' guid={it.Guid} shop={(it.ShopItem != null ? it.ShopItem.Price.ToString() : "-")} term={it.Name?.mTerm}");
            }
        }

        private static readonly string[] BowlExclude = { "kitten", "puppy", "rodent", "small", "slow", "kidney", "decoration", "large bowl", "small bowl" };

        /// <summary>Biggest regular (dog/cat) bowl of the given kind that is sold in the shop.</summary>
        private static ItemData? PickBase(List<ItemData> items, string kind)
        {
            ItemData? best = null; int bestScore = -1;
            foreach (var it in items)
            {
                if (it.ShopItem == null) continue;
                var n = it.name.ToLowerInvariant();
                if (!n.Contains("bowl") || !n.Contains(kind)) continue;
                if (BowlExclude.Any(n.Contains)) continue;
                int score = n.Contains("very big") ? 3 : n.Contains("big") ? 2 : 1;
                if (score > bestScore) { best = it; bestScore = score; }
            }
            if (best != null) Module.Log.LogDebug($"{kind} dispenser based on '{best.name}' ({best.Guid}), price {best.ShopItem.Price}");
            return best;
        }

        private static void Build(DispenserDef d)
        {
            var b = d.Base!;

            var data = Object.Instantiate(b);
            data.name = d.NameEn;
            data.hideFlags = HideFlags.DontUnloadUnusedAsset;
            data._Guid_k__BackingField = d.Guid;
            data._IsLoaded_k__BackingField = false;
            data._cachedReference = null;
            data._IElementAddressable_Database_k__BackingField = b._IElementAddressable_Database_k__BackingField;
            var name = data.Name; name.mTerm = d.NameTerm; data.Name = name;

            try { data.InventoryItemData = MakeInventoryData(b.InventoryItemData, d); }
            catch (Exception e) { Module.Log.LogWarning($"{d.Id}: AS1 icon failed, using the bowl icon: {e.Message}"); }

            var shop = Object.Instantiate(b.ShopItem);
            shop.name = d.NameEn + " Shop";
            shop.hideFlags = HideFlags.DontUnloadUnusedAsset;
            shop._ItemData_k__BackingField = data;
            shop._Price_k__BackingField = RoundPrice(b.ShopItem.Price * PriceMultiplier);
            shop._SortingOrderPriority_k__BackingField = b.ShopItem.SortingOrderPriority + 1;
            var info = shop._MoreInfoContent_k__BackingField; info.mTerm = d.DescTerm; shop._MoreInfoContent_k__BackingField = info;
            data.ShopItem = shop;

            d.Data = data;
            d.Shop = shop;
            Module.Log.LogDebug($"Registered '{d.NameEn}' guid={d.Guid} price={shop.Price}");
        }

        /// <summary>Copy of the bowl's inventory data with the AS1 dispenser icon.</summary>
        private static InventoryItemData MakeInventoryData(InventoryItemData src, DispenserDef d)
        {
            var inv = Object.Instantiate(src);
            inv.name = d.NameEn + " Inventory";
            inv.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var baseIcon = src.Icon;
            var icon = baseIcon != null ? Object.Instantiate(baseIcon) : ScriptableObject.CreateInstance<UIMipmap>();
            icon.name = d.NameEn + " Icon";
            icon.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var sp = As1Assets.LoadSprite(d.Icon);
            icon.M64 = sp; icon.M128 = sp; icon.M256 = sp; icon.M512 = sp; icon.M1024 = null;
            icon._IsLoaded_k__BackingField = true;
            icon._cachedReference = icon;
            inv._Icon_k__BackingField = icon;
            return inv;
        }

        private static int RoundPrice(float p) => Math.Max(5, (int)Math.Round(p / 5f) * 5);

        private static void AddToItemDb(ItemDataDatabase db, DispenserDef d)
        {
            if (db.Entries != null && db.Entries.ContainsKey(d.Guid)) return;
            db.EntryList.Add(d.Data);
            db.GuidsList?.Add(d.Guid);
            db.Entries?.Add(d.Guid, d.Data);
        }

        private static void AddToShopDb(ShopItemDatabase db, DispenserDef d)
        {
            var list = db.EntryList;
            if (list == null) return;
            bool hasBase = false;
            foreach (var s in list) if (s != null && s.Pointer == d.Base!.ShopItem.Pointer) { hasBase = true; break; }
            if (!hasBase) return;
            if (db.Entries != null && db.Entries.ContainsKey(d.Guid)) return;
            list.Add(d.Shop);
            db.GuidsList?.Add(d.Guid);
            db.Entries?.Add(d.Guid, d.Shop);
            Module.Log.LogDebug($"Added '{d.NameEn}' to shop database '{db.name}'");
        }

        // ================================================================ prefab

        /// <summary>Returns (building once) the dispenser prefab: a copy of the loaded bowl prefab with a big tank and the AS1 model.</summary>
        internal static ServiceLocator GetPrefab(DispenserDef d, ServiceLocator src)
        {
            if (d.Clone != null && d.CloneSource == src.Pointer)
            {
                if (d.CloneLocator != null) return d.CloneLocator;
                var cached = d.Clone.GetComponent<ServiceLocator>();
                if (cached != null) return d.CloneLocator = cached;
            }
            d.CloneLocator = null;
            if (d.Clone != null) Object.Destroy(d.Clone);

            if (_holder == null)
            {
                _holder = new GameObject("PetDispensers Prefabs");
                _holder.SetActive(false); // children never Awake
                _holder.hideFlags = HideFlags.HideAndDontSave;
                Object.DontDestroyOnLoad(_holder);
            }

            var go = Object.Instantiate(src.gameObject, _holder.transform, false);
            go.name = d.NameEn;

            foreach (var c in go.GetComponentsInChildren<ItemDataContainer>(true)) c.ItemData = d.Data;

            foreach (var s in go.GetComponentsInChildren<AIASvcInternalStateSupply>(true))
            {
                if (s.Supplies == null) continue;
                foreach (var sup in s.Supplies)
                {
                    if (sup == null) continue;
                    var before = sup.MaxAmountOfSupply;
                    sup._MaxAmountOfSupply_k__BackingField = before * CapacityMultiplier;
                    Module.Log.LogDebug($"{d.Id}: supply '{sup.SuppliedState?.name}' max {before} -> {sup.MaxAmountOfSupply} (limited={sup.LimitedSupply})");
                }
            }

            try { As1Model.Apply(go, d); }
            catch (Exception e) { Module.Log.LogError($"{d.Id}: AS1 model swap failed, it will look like the bowl: {e}"); }

            d.Clone = go;
            d.CloneSource = src.Pointer;
            return go.GetComponent<ServiceLocator>();
        }
    }
}
