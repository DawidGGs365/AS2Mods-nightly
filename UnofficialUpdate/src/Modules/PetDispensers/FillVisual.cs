using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace UnofficialUpdate.PetDispensers
{
    /// <summary>
    /// AS1 behaviour: the tank keeps the tray topped up, so the tray looks full until less than one
    /// bowl's worth is left, then drains like a normal bowl. Only the visual changes; AI and saves
    /// keep using the real total amount.
    /// </summary>
    [HarmonyPatch(typeof(AIInternalStateSupplyVisuals), "UpdateVisuals")]
    internal static class FillVisual
    {
        private static void Postfix(AIInternalStateSupplyVisuals __instance)
        {
            try
            {
                if (!Check(__instance)) return;
                var supply = __instance._supply;
                var vis = __instance._visualsToScale;
                if (supply == null || vis == null) return;
                float p = supply.GetPercentageFill();
                if (p <= 0f) return; // vanilla hides it when empty
                float shown = Mathf.Clamp01(p * Dispensers.CapacityMultiplier);
                var start = __instance._startScale;
                float xz = __instance._minXZ + (start.x - __instance._minXZ) * shown;
                float y = __instance._minY + (start.y - __instance._minY) * shown;
                vis.transform.localScale = new Vector3(xz, y, xz);
            }
            catch (Exception e) { Module.Log.LogDebug("FillVisual: " + e.Message); }
        }

        // Runs for every bowl's visual update; whether a visual belongs to a dispenser never changes, so it's looked up
        // once per object instead of GetComponentInParent every time.
        private static readonly Dictionary<int, bool> IsDispenser = new();   // by instance ID: never reused in a session

        private static bool Check(AIInternalStateSupplyVisuals v)
        {
            int id = v.GetInstanceID();
            if (IsDispenser.TryGetValue(id, out bool known)) return known;
            var c = v.GetComponentInParent<ItemDataContainer>(true);
            bool result = c != null && Dispensers.Find(c.ItemData) != null;
            if (c == null || c.ItemData == null) return result;   // not set up yet: ask again next time
            IsDispenser[id] = result;
            return result;
        }
    }
}
