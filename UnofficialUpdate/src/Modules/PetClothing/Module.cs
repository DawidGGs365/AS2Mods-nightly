using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate.PetClothing
{
    /// <summary>Pet Clothing: pets keep the outfit they were dressed in at the Photo Booth, also across save / load (see <see cref="Patches"/>, <see cref="OutfitStore"/>).</summary>
    internal static class Module
    {
        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<bool> Enabled = null!;

        internal static void Init(BasePlugin host, ModPage page, string section)
        {
            Enabled = host.Config.Bind(section, "KeepOutfit", true, "Pets keep the outfit they were dressed in at the Photo Booth after leaving it, and after loading a save.");
            page.Toggle("Pets keep their outfit", Enabled);

            OutfitStore.MainThread = Environment.CurrentManagedThreadId;
            host.AddComponent<OutfitStore.Runner>();
        }
    }
}
