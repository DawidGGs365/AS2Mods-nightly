using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace UnofficialUpdate.SleepAnytime
{
    /// <summary>
    /// The bed's GoToSleep.Available returns false while the current hour is inside GoToSleep._lockedSleepHours
    /// (x..y, set in the prefab; the bed only works from 6 PM). Emptying that range removes just the time lock;
    /// every other vanilla check (and the wake-up hour) stays as it is. The original range is remembered per bed,
    /// so switching the setting off puts the lock back.
    /// </summary>
    [HarmonyPatch(typeof(GoToSleep), nameof(GoToSleep.Available))]
    internal static class UnlockBed
    {
        private static readonly Vector2 Never = new(-1f, -1f);
        private static readonly Dictionary<IntPtr, Vector2> Original = new();

        private static void Prefix(GoToSleep __instance)
        {
            var hours = __instance._lockedSleepHours;
            if (Module.Enabled.Value)
            {
                if (hours == Never) return;
                Original[__instance.Pointer] = hours;
                __instance._lockedSleepHours = Never;
                Module.Log.LogInfo($"Bed unlocked (was locked {hours.x:0}:00-{hours.y:0}:00).");
            }
            else if (hours == Never && Original.TryGetValue(__instance.Pointer, out var locked))
                __instance._lockedSleepHours = locked;
        }
    }
}
