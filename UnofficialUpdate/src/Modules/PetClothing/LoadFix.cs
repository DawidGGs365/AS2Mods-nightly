using System;
using HarmonyLib;

namespace UnofficialUpdate.PetClothing
{
    /// <summary>
    /// Lets a pet's saved outfit load outside the Photo Booth.
    ///
    /// Game internals (GameAssembly disassembly):
    ///   CustomizationController.Initialize(CustomizationData) -> GenerateCharacter(List&lt;ClothWithMaterialID&gt;). For each saved
    ///   item it takes the BodyPartController of the item's ClothPart and checks its public bool ShouldBeLoaded (0x79).
    ///   True: the item is looked up by guid path (ClothDatabase) and spawned with its material.
    ///   False: the saved item is skipped and SpawnRandomOutfit(onlyAvailable) is called instead, which for a pet's body parts
    ///   gives nothing, so the clothes are simply gone.
    ///   Pets are only meant to wear clothes in the booth, so their body parts are not marked to be loaded.
    /// This sets ShouldBeLoaded on a pet's body parts right before the outfit is applied (the game's own load and
    /// <see cref="OutfitStore"/>'s restore both go through Initialize). People (adopters, workers, the player) are untouched.
    /// </summary>
    [HarmonyPatch(typeof(CustomizationController), nameof(CustomizationController.Initialize), new[] { typeof(CustomizationData) })]
    internal static class LoadFix
    {
        private static void Prefix(CustomizationController __instance, CustomizationData save)
        {
            try
            {
                if (!Module.Enabled.Value || __instance == null || save?.Outfit == null || save.Outfit.Count == 0) return;
                if (__instance.GetComponentInParent<PetServiceLocator>(true) == null) return;
                var parts = __instance.GetBodyPartControllers();
                if (parts == null) return;
                int flipped = 0;
                for (int i = 0; i < parts.Count; i++)
                {
                    var p = parts[i];
                    if (p == null || p.ShouldBeLoaded) continue;
                    p.ShouldBeLoaded = true;
                    flipped++;
                }
                if (flipped > 0) Module.Log.LogInfo($"Pet outfit: {flipped} of {parts.Count} body parts were not set to load, now are.");
            }
            catch (Exception e) { Module.Log.LogError("Pet outfit load fix failed: " + e); }
        }
    }
}
