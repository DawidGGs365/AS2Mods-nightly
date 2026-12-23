using HarmonyLib;

namespace UnofficialUpdate.AutosaveTools
{
    // Every autosave (the game's timer and anything else calling TrySave) becomes a raw save.
    // Returning false skips the original TrySave, so none of AutoSave's rotation/backup code runs.
    [HarmonyPatch(typeof(AutoSave), nameof(AutoSave.TrySave))]
    public static class Patch_TrySave
    {
        [HarmonyPrefix]
        public static bool Prefix(AutoSave __instance)
        {
            if (Multiplayer.IsGuest) return true;   // guest: stay out of the way, the game does what it did before the mod
            RawSave.Perform(__instance);
            return false;
        }
    }
}
