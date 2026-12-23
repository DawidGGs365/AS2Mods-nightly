using System;
using System.Collections.Generic;
using HarmonyLib;

namespace UnofficialUpdate.SpeedMod
{
    /// <summary>
    /// Player movement is FPSMovement (CharacterController); the old PlayerMovement class is unused 2D template code.
    /// FPSMovement.MoveLocal / MoveWorld compute the speed inline every call (CalculateSpeed is inlined):
    ///   target = _movementSettings.MovementSpeed (x SprintSpeedModification when sprinting)
    ///   _actualSpeed = SmoothDamp(_actualSpeed, target) * speedMultiplier (slow-down effects)
    /// So we scale MovementSpeed for the duration of the call and restore it right after. The settings asset may be
    /// shared, and restoring keeps every other reader (and the asset itself) untouched. speedMultiplier must NOT be
    /// scaled above 1: it multiplies the smoothed value every frame and would grow without limit.
    /// Applied only to the player's FPSMovement (the one with a PlayerInputReader), changes apply live.
    /// </summary>
    [HarmonyPatch(typeof(FPSMovement))]
    internal static class MovePatches
    {
        /// <summary>
        /// FPSMovement instance ID → is the player. Keyed by instance ID, not the native pointer: after a scene unload the
        /// pointer can be reused by another object, which would inherit the old answer. Instance IDs are never reused within a
        /// session; entries of destroyed objects are dropped when the cache gets large (a scene has only a few FPSMovements).
        /// </summary>
        private static readonly Dictionary<int, bool> IsPlayer = new();
        private const int MaxCached = 64;

        private static bool Eligible(FPSMovement m)
        {
            int id = m.GetInstanceID();
            if (!IsPlayer.TryGetValue(id, out var p))
            {
                if (IsPlayer.Count >= MaxCached) IsPlayer.Clear();   // only stale entries pile up; live ones are re-checked once
                p = m.GetComponentInParent<PlayerInputReader>() != null || m.GetComponent<PlayerInputReader>() != null;
                IsPlayer[id] = p;
                Module.Log.LogDebug($"FPSMovement on '{m.gameObject.name}': {(p ? "player, speed scaled" : "not the player, left alone")}.");
            }
            return p;
        }

        private static void Scale(FPSMovement m, ref float state)
        {
            state = float.NaN;
            if (!Module.Enabled.Value) return;
            var s = m._movementSettings;
            if (s == null || !Eligible(m)) return;
            state = s._MovementSpeed_k__BackingField;
            s._MovementSpeed_k__BackingField = state * Module.Multiplier.Value;
        }

        private static void Restore(FPSMovement m, float state)
        {
            if (float.IsNaN(state)) return;
            var s = m._movementSettings;
            if (s != null) s._MovementSpeed_k__BackingField = state;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(FPSMovement.MoveLocal))]
        private static void MoveLocalPre(FPSMovement __instance, ref float __state) => Scale(__instance, ref __state);

        [HarmonyFinalizer, HarmonyPatch(nameof(FPSMovement.MoveLocal))]
        private static void MoveLocalFin(FPSMovement __instance, float __state) => Restore(__instance, __state);

        [HarmonyPrefix, HarmonyPatch(nameof(FPSMovement.MoveWorld))]
        private static void MoveWorldPre(FPSMovement __instance, ref float __state) => Scale(__instance, ref __state);

        [HarmonyFinalizer, HarmonyPatch(nameof(FPSMovement.MoveWorld))]
        private static void MoveWorldFin(FPSMovement __instance, float __state) => Restore(__instance, __state);
    }
}
