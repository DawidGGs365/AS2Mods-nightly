using System;
using HarmonyLib;

namespace UnofficialUpdate.PetDispensers
{
    /// <summary>Register before anything looks items up: shop window, save loading, item spawning.</summary>
    [HarmonyPatch]
    internal static class RegisterPatches
    {
        [HarmonyPrefix, HarmonyPatch(typeof(ShopTabletUI), nameof(ShopTabletUI.CustomAwake))]
        private static void ShopAwake() => Dispensers.EnsureRegistered();

        [HarmonyPrefix, HarmonyPatch(typeof(ShopTabletUI), nameof(ShopTabletUI.InitializeShop))]
        private static void ShopInit() => Dispensers.EnsureRegistered();

        [HarmonyPrefix, HarmonyPatch(typeof(ItemsManager), nameof(ItemsManager.Initialize))]
        private static void ItemsInit() => Dispensers.EnsureRegistered();

        [HarmonyPrefix, HarmonyPatch(typeof(ItemsManager), nameof(ItemsManager.SpawnItem), new[] { typeof(string), typeof(UnityEngine.Vector3), typeof(UnityEngine.Quaternion), typeof(ItemSaveData), typeof(bool) })]
        private static void SpawnByGuid() => Dispensers.EnsureRegistered();

        [HarmonyPrefix, HarmonyPatch(typeof(ItemsManager), nameof(ItemsManager.SpawnItem), new[] { typeof(ItemSaveData) })]
        private static void SpawnBySave() => Dispensers.EnsureRegistered();
    }

    /// <summary>Our ItemData shares the bowl's addressable; hand out the dispenser copy of the loaded bowl prefab instead.</summary>
    [HarmonyPatch(typeof(ItemData), nameof(ItemData.Prefab), MethodType.Getter)]
    internal static class PrefabPatch
    {
        private static void Postfix(ItemData __instance, ref ServiceLocator __result)
        {
            if (__result == null) return;
            var d = Dispensers.Find(__instance);
            if (d == null) return;
            try { __result = Dispensers.GetPrefab(d, __result); }
            catch (Exception e) { Module.Log.LogError($"{d.Id}: prefab build failed: {e}"); }
        }
    }
}
