using System;
using HarmonyLib;

namespace UnofficialUpdate.PetClothing
{
    /// <summary>
    /// Pets keep the outfit they were dressed in at the Photo Booth after leaving it.
    ///
    /// Game internals (GameAssembly disassembly):
    ///   AIStationPhotoBooth.ReleaseAI(pet) -> pet's CustomizationController.DeleteCurrentOutfit() -> AIStation.ReleaseAI.
    ///   That is the only gameplay caller of DeleteCurrentOutfit (the other one is the dev-only ClothesVisualTester).
    ///   Skipping the delete keeps the clothes on the pet while the game runs. To undress a pet, put it back in the booth
    ///   and remove the clothes there.
    ///   Across save / load the game does not apply a pet's saved clothes outside the booth (see <see cref="LoadFix"/>);
    ///   <see cref="OutfitStore"/> additionally keeps them in the save itself and puts them back after a load.
    /// </summary>
    [HarmonyPatch]
    internal static class Patches
    {
        [ThreadStatic] private static int _releasingFromBooth;

        [HarmonyPrefix, HarmonyPatch(typeof(AIStationPhotoBooth), nameof(AIStationPhotoBooth.ReleaseAI))]
        private static void ReleaseAI_Prefix() => _releasingFromBooth++;

        [HarmonyFinalizer, HarmonyPatch(typeof(AIStationPhotoBooth), nameof(AIStationPhotoBooth.ReleaseAI))]
        private static void ReleaseAI_Finalizer() => _releasingFromBooth--;

        [HarmonyPrefix, HarmonyPatch(typeof(CustomizationController), nameof(CustomizationController.DeleteCurrentOutfit))]
        private static bool DeleteCurrentOutfit_Prefix() => !Module.Enabled.Value || _releasingFromBooth <= 0;
    }
}
