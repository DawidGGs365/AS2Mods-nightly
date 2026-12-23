using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace UnofficialUpdate.PetDispensers
{
    /// <summary>
    /// Animal Shelter 1's Automatic Water / Food Dispenser as normal shop items: each is a new ItemData + ShopItem cloned from a
    /// vanilla big bowl (same supply AI, refilled with bottles / food bags) with a large built-in tank and the AS1 model.
    /// Saves natively under its own item GUID.
    /// </summary>
    internal static class Module
    {
        /// <summary>Stable ID of this module (tablet app / Harmony instance).</summary>
        internal const string Id = "com.dawidggs.petdispensers";
        internal const string Name = "Pet Dispensers";

        internal static ModLog Log => Plugin.SharedLog;
        /// <summary>Log the bowl / dispenser prefab trees when building (debug aid).</summary>
        internal static readonly bool DumpHierarchy = false;
    }
}
