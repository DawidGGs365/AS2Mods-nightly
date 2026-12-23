using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace FreeCam
{
    /// <summary>While flying, the local player doesn't walk or turn (other players and NPCs are left alone).</summary>
    [HarmonyPatch]
    internal static class FreezePlayer
    {
        private static readonly Dictionary<IntPtr, bool> IsPlayer = new();

        /// <summary>False (= skip the original) when the free camera is on and this component belongs to the local player.</summary>
        private static bool Allow(Component c)
        {
            if (!FreeCamDriver.Active) return true;
            if (!IsPlayer.TryGetValue(c.Pointer, out var p))
            {
                p = c.GetComponentInParent<PlayerInputReader>() != null || c.GetComponent<PlayerInputReader>() != null;
                IsPlayer[c.Pointer] = p;
            }
            return !p;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(FPSMovement), nameof(FPSMovement.MoveLocal))]
        private static bool MoveLocal(FPSMovement __instance) => Allow(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(FPSMovement), nameof(FPSMovement.MoveWorld))]
        private static bool MoveWorld(FPSMovement __instance) => Allow(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(FPSCharacterRotator), nameof(FPSCharacterRotator.Rotate), new[] { typeof(float) })]
        private static bool TurnBody(FPSCharacterRotator __instance) => Allow(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(FPSCharacterRotator), nameof(FPSCharacterRotator.Rotate), new[] { typeof(float), typeof(float), typeof(float) })]
        private static bool TurnBodyLimited(FPSCharacterRotator __instance) => Allow(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(PlayerCameraRotator), nameof(PlayerCameraRotator.Rotate))]
        private static bool TurnHead(PlayerCameraRotator __instance) => Allow(__instance);
    }
}
