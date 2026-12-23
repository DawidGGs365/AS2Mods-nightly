using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace DLCUnlocker;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Log = null!;
    internal static ConfigEntry<bool>   UnlockAll    = null!;
    internal static ConfigEntry<string> SpecificDLCs = null!;

    private Harmony _harmony = null!;

    public override void Load()
    {
        Log = base.Log;

        // Available DLC names changed completely from the Mono version.
        // Old game: Photographer, DogsCatsTextures, KittensAndPuppies, Horses, FreeDLC, VetDLC + seasonals
        // New game: Rodents, Vet, AdditionalPets1 (no seasonal DLCs)
        UnlockAll = Config.Bind(
            "General",
            "UnlockAllDLCs",
            true,
            "If true, all DLCs are unlocked. Available DLC names: Rodents, Vet, AdditionalPets1.");

        SpecificDLCs = Config.Bind(
            "General",
            "SpecificDLCs",
            "",
            "Comma-separated DLC names to unlock when UnlockAllDLCs is false. " +
            "Available: Rodents, Vet, AdditionalPets1.");

        _harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
        _harmony.PatchAll();

        Log.LogInfo($"{MyPluginInfo.PLUGIN_GUID} v{MyPluginInfo.PLUGIN_VERSION} loaded.");
    }

    internal static bool ShouldUnlock(DLCInfo dlc)
    {
        if (dlc == DLCInfo.None) return false;
        if (UnlockAll.Value) return true;

        string name = dlc.ToString();
        foreach (string entry in SpecificDLCs.Value.Split(','))
            if (entry.Trim().Equals(name, System.StringComparison.OrdinalIgnoreCase))
                return true;

        return false;
    }
}
