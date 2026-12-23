using HarmonyLib;

namespace UnofficialUpdate.TagCountdownFix
{
    /// <summary>
    /// Pet tag starts with a 3-second countdown instead of 6 (also used by Unofficial Update).
    ///
    /// Game internals (GameAssembly disassembly):
    ///   PetTagGameGiveItem.ServerPerform (giving the tag item to a pet) -> PetTagGameItem.ServerTryStartGame
    ///   -> StartCoroutine(CountDownTime). CountDownTime copies _timeTillCanTakeItemBack (6.0, set in the ctor) into
    ///   _timeTillCanTakeItemBackLeft and waits one second per step, sending the "3" / "2" / "1" notifications only at
    ///   3, 2 and 1 - so the first 3 seconds pass silently. TakeBackAvailable() blocks the player until it reaches 0.
    /// </summary>
    [HarmonyPatch(typeof(PetTagGameItem), nameof(PetTagGameItem.ServerTryStartGame))]
    internal static class TagPatch
    {
        public const float Countdown = 3f;

        private static void Prefix(PetTagGameItem __instance)
        {
            if (Module.Enabled.Value) __instance._timeTillCanTakeItemBack = Countdown;
        }
    }
}
