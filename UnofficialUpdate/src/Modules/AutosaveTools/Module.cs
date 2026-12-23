using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate.AutosaveTools
{
    /// <summary>Autosave Tools: raw saves to one file, save on quit, a "Save game now" button and stuck-reset after loading.</summary>
    internal static class Module
    {
        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<string> SaveName = null!;
        internal static ConfigEntry<bool> DebugLogging = null!;
        internal static ConfigEntry<bool> ShowSaveNotification = null!;
        internal static ConfigEntry<bool> SaveOnQuit = null!;
        internal static ConfigEntry<bool> SyncSaveName = null!;
        internal static ConfigEntry<bool> ResetPositionsOnLoad = null!;

        /// <summary>Binds the settings into <paramref name="section"/> and adds the Mods-tab rows.</summary>
        internal static void Init(BasePlugin host, ModPage page, string section)
        {
            var cfg = host.Config;

            SaveName = cfg.Bind(section, "SaveName", "AutoSave",
                "File name used for every save. Each save overwrites this one file (raw save, no backups or rotation).");
            DebugLogging = cfg.Bind(section, "DebugLogging", false,
                "Log the contents of the save folder before and after each save (use to find leftover files).");
            ShowSaveNotification = cfg.Bind(section, "ShowSaveNotification", true,
                "Show the game's own autosave popup after each save (and its 'couldn't save' / 'can't save right now' popups on failure).");
            SaveOnQuit = cfg.Bind(section, "SaveOnQuit", true,
                "Pause menu 'Quit to desktop' and 'Quit to main menu' save (raw save to SaveName) before quitting. If the save fails you are asked whether to quit anyway. As a guest in someone else's game nothing is saved.");
            SyncSaveName = cfg.Bind(section, "SyncSaveName", true,
                "Raw saves go to the save file you loaded (or last saved to from the game's Save window). SaveName is only used for a new game that hasn't been saved yet, or when this is off.");
            ResetPositionsOnLoad = cfg.Bind(section, "ResetPositionsOnLoad", false,
                "After a save finishes loading, reset the player and the pets like the game's Help menu buttons do (fixes being stuck).");

            page
                .Toggle("Show save popup", ShowSaveNotification)
                .Toggle("Save when quitting the game", SaveOnQuit)
                .Toggle("Save to the currently loaded save", SyncSaveName)
                .Text("Save file name", SaveName, ValidateSaveName).EnabledWhen(SyncSaveName, false)
                .Toggle("Reset player and pets after loading", ResetPositionsOnLoad)
                .Button("Save game now", "Save", SaveNow);
        }

        private static string? ValidateSaveName(string name)
        {
            if (name.Length == 0) return "can't be empty";
            char[] invalid = Path.GetInvalidFileNameChars();
            return name.Any(c => invalid.Contains(c)) ? "invalid character" : null;
        }

        private static string SaveNow()
        {
            if (Multiplayer.IsGuest) return "not available as a guest";
            var auto = UnityEngine.Object.FindObjectOfType<AutoSave>();
            if (auto == null) return "no game loaded";
            return RawSave.Perform(auto) ? $"saved to '{SaveSlot.Target}' {DateTime.Now:HH:mm:ss}" : "failed - see log";
        }
    }
}
