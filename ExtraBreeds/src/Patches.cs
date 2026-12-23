using System;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object = UnityEngine.Object;

namespace ExtraBreeds
{
    /// <summary>
    /// Build and register the breeds before a save loads (also done on every scene load, see Plugin).
    /// Don't hook DatabasesManager.CustomAwake: the game runs it on every database lookup (dozens of times a second).
    /// </summary>
    [HarmonyPatch]
    internal static class RegisterPatches
    {
        [HarmonyPrefix, HarmonyPatch(typeof(PetManager), nameof(PetManager.Initialize))]
        private static void PetManagerInit() => Breeds.Ensure();

        [HarmonyPostfix, HarmonyPatch(typeof(PetManager), nameof(PetManager.Initialize))]
        private static void PetManagerInitPost(PetManager __instance)
            => Breeds.Once(__instance, () => Breeds.AddWeighted(__instance.BasePetListToGenerate, "PetManager"));
    }

    /// <summary>
    /// Pure "what does this breed allow" lookups: answer them for our breed exactly like for its base breed
    /// (cage sizes, diseases, favourite food, diagnoses, X-ray scans).
    /// </summary>
    [HarmonyPatch]
    internal static class AliasPatches
    {
        [HarmonyPrefix, HarmonyPatch(typeof(CageObject), nameof(CageObject.IsPetAllowedInHere))]
        private static void Cage(ref PetBreed breed) => breed = Breeds.Alias(breed)!;

        [HarmonyPrefix, HarmonyPatch(typeof(LittlePetCagePutter), nameof(LittlePetCagePutter.CanPutBreedIn))]
        private static void LittleCage(ref PetBreed breed) => breed = Breeds.Alias(breed)!;

        [HarmonyPrefix, HarmonyPatch(typeof(LittleCagesVisualiser3D), nameof(LittleCagesVisualiser3D.GetNumberOfSpotsForPet))]
        private static void Spots(ref PetBreed pet) => pet = Breeds.Alias(pet)!;

        [HarmonyPrefix, HarmonyPatch(typeof(Disease), nameof(Disease.CanDiseaseBeAppliedToAnimal))]
        private static void DiseaseBreed(ref PetBreed breed) => breed = Breeds.Alias(breed)!;

        [HarmonyPrefix, HarmonyPatch(typeof(DiagnoseInfo), nameof(DiagnoseInfo.IsAvailable))]
        private static void Diagnose(ref PetBreed breed) => breed = Breeds.Alias(breed)!;

        [HarmonyPrefix, HarmonyPatch(typeof(AIASPGetGoodFoodBonus), "GetGoodFoodForPet")]
        private static void GoodFood(ref PetBreed breed) => breed = Breeds.Alias(breed)!;

        [HarmonyPrefix, HarmonyPatch(typeof(RTGScanTypeContainer), nameof(RTGScanTypeContainer.GetBreedScanInfo))]
        private static void Scan(ref PetBreed breed) => breed = Breeds.Alias(breed)!;
    }

    /// <summary>Breed lists inside scene objects: add our breeds next to their base the first time they are used.</summary>
    [HarmonyPatch]
    internal static class ListPatches
    {
        [HarmonyPrefix, HarmonyPatch(typeof(AIStateBreakpointTasksGenerator), "GetTasksForPet")]
        private static void BreakpointTasks(AIStateBreakpointTasksGenerator __instance)
            => Breeds.Once(__instance, () =>
            {
                var lists = __instance._tasksForPets;
                if (lists == null) return;
                foreach (var l in lists) Breeds.AddPlain(l?.Breeds);
            });

        /// <summary>Washing tools work faster/slower per breed: give ours the base breed's multiplier.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(WashingTool), nameof(WashingTool.CustomAwake))]
        private static void Washing(WashingTool __instance)
            => Breeds.Once(__instance, () =>
            {
                var arr = __instance._petBreedBasedEfficiencies;
                if (arr == null) return;
                var extra = new System.Collections.Generic.List<PetBreedBasedEfficiency>();
                foreach (var e in arr)
                {
                    if (e?.PetBreed == null) continue;
                    foreach (var d in BreedDefs.All)
                    {
                        PetBreed? ours = e.PetBreed.Pointer == d.BaseAdult?.Pointer ? d.Adult
                                       : e.PetBreed.Pointer == d.BasePuppy?.Pointer ? d.Puppy : null;
                        if (ours == null) continue;
                        var c = Object.Instantiate(e);
                        c.hideFlags = UnityEngine.HideFlags.DontUnloadUnusedAsset;
                        c._PetBreed_k__BackingField = ours;
                        extra.Add(c);
                    }
                }
                if (extra.Count == 0) return;
                var res = new Il2CppReferenceArray<PetBreedBasedEfficiency>(arr.Length + extra.Count);
                for (int i = 0; i < arr.Length; i++) res[i] = arr[i];
                for (int i = 0; i < extra.Count; i++) res[arr.Length + i] = extra[i];
                __instance._petBreedBasedEfficiencies = res;
            });
    }

    /// <summary>Per-pet body tweaks once a pet is spawned (new, loaded or grown up).</summary>
    [HarmonyPatch(typeof(PetManager), nameof(PetManager.InitializePet))]
    internal static class PetSpawnPatch
    {
        private static void Postfix(PetServiceLocator petServiceLocator, PetSaveInfo initializationData)
        {
            try
            {
                var info = initializationData?.PetStaticInfo;
                var d = Breeds.FindByGuid(info?.PetBreedGuid);
                if (d == null || petServiceLocator == null) return;
                Bobtail.Apply(petServiceLocator.gameObject, d, info!.PetID);
            }
            catch (Exception e) { Plugin.Log.LogError("Pet setup failed: " + e); }
        }
    }
}
