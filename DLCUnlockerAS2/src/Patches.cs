using HarmonyLib;
using Il2CppSystem.Collections.Generic;
using System;

namespace DLCUnlocker;

[HarmonyPatch(typeof(DLCData), nameof(DLCData.IsAvailable))]
public static class Patch_DLCData_IsAvailable
{
    [HarmonyPostfix]
    public static void Postfix(DLCData __instance, ref bool __result)
    {
        if (__result) return;
        // Usunięte: if (!__instance.HasDLCInfo) return;
        // HasDLCInfo może być false gdy DLC nie pochodzi ze Steam,
        // ale właśnie to chcemy ominąć.
        if (__instance.Info == DLCInfo.None) return;

        if (!Plugin.UnlockAll.Value && !Plugin.ShouldUnlock(__instance.Info)) return;

        __result = true;
        Plugin.Log.LogInfo($"Unlocked: {__instance.Info}");
    }
}

[HarmonyPatch(typeof(DLCManager), "GetUnlockedDLCS")] // string zamiast nameof — metoda jest prywatna
public static class Patch_DLCManager_GetUnlockedDLCS
{
    [HarmonyPostfix]
    public static void Postfix(ref List<DLCInfo> __result)
    {
        __result ??= new List<DLCInfo>();

        foreach (DLCInfo dlc in Enum.GetValues(typeof(DLCInfo)))
        {
            if (!Plugin.ShouldUnlock(dlc)) continue;
            if (__result.Contains(dlc)) continue;

            __result.Add(dlc);
            Plugin.Log.LogInfo($"Injected: {dlc} | InList: {__result.Contains(dlc)}");
        }
    }
}
