using System;
using HarmonyLib;

namespace UnofficialUpdate.RealtimeScale
{
    /// <summary>
    /// WorldTimeManager.SetNewInGameTimeScale(value, validate) just writes &lt;InGameTimeScale&gt;k__BackingField (tiny, may be
    /// inlined into some callers), so Initialize is hooked too. The game's own value is remembered so the switch can
    /// be turned off live.
    /// </summary>
    [HarmonyPatch(typeof(WorldTimeManager))]
    internal static class TimePatches
    {
        private static float _gameScale = 1f;
        private static WorldTimeManager? _live;

        [HarmonyPostfix, HarmonyPatch(nameof(WorldTimeManager.SetNewInGameTimeScale))]
        private static void SetNewInGameTimeScale_Postfix(WorldTimeManager __instance, float value)
        {
            if (value > 0f) _gameScale = value;
            Apply(__instance);
        }

        [HarmonyPostfix, HarmonyPatch(nameof(WorldTimeManager.Initialize))]
        private static void Initialize_Postfix(WorldTimeManager __instance)
        {
            float current = __instance._InGameTimeScale_k__BackingField;
            if (current > 0f && Math.Abs(current - Module.RealtimeScale) > 1e-6f) _gameScale = current;
            Apply(__instance);
        }

        private static void Apply(WorldTimeManager wtm)
        {
            _live = wtm;
            wtm._InGameTimeScale_k__BackingField = Module.RealtimeClock.Value ? Module.RealtimeScale : _gameScale;
        }

        internal static void ApplyToLive()
        {
            try
            {
                if (_live == null) _live = UnityEngine.Object.FindObjectOfType<WorldTimeManager>();
                if (_live != null) Apply(_live);
            }
            catch (Exception ex) { Module.Log.LogWarning($"Could not apply the clock setting now: {ex.Message}"); }
        }
    }
}
