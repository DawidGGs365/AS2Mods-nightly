using System;
using HarmonyLib;

namespace UnofficialUpdate.AutosaveTools
{
    /// <summary>
    /// Remembers which save file is "current", so the raw save can write back to it instead of a fixed name.
    ///   LoadWindow.TryLoadSelected(panel, ...): the game's Load window (main menu and in-game) picks
    ///     panel.SaveDataInfo.FileName; it can still abort (missing DLC), so the name is only pending until
    ///     LoadWindow.Run starts the load (or SceneSaveService.FullyLoaded, as a fallback).
    ///     A backup resolves to the main save it belongs to (header PrimeBackupsFileName).
    ///   LoadGame.LoadNewGame / SaveLoadManager.TryLoadNewGame: new game, no current save.
    ///   SaveWindow.TryToSaveFile(fileName, ...): the game's Save window; a manual save to a new name becomes current.
    /// Note: SaveLoadManager.TryLoadSave is NOT used by the real Load window (only by the legacy MainMenu.LoadGame
    /// with a fixed serialized folder name), which is why 2.1.0 never picked up the loaded save.
    /// Until a save is loaded or saved manually (fresh new game), the configured SaveName is used.
    /// </summary>
    internal static class SaveSlot
    {
        private static string? _pending;

        /// <summary>Name of the loaded / last manually saved file, or null.</summary>
        public static string? Current { get; private set; }

        /// <summary>The file the raw save writes to.</summary>
        public static string Target => Module.SyncSaveName.Value && !string.IsNullOrEmpty(Current) ? Current! : Module.SaveName.Value;

        private static string? Normalize(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();
            if (name.EndsWith(".save", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 5);
            return name.Length == 0 ? null : name;
        }

        private static void Commit(string how)
        {
            if (_pending == null) return;
            Current = _pending;
            _pending = null;
            Module.Log.LogInfo($"{how}: current save is '{Current}' - raw saves {(Module.SyncSaveName.Value ? "go to this file" : $"still go to '{Module.SaveName.Value}' (sync off)")}.");
        }

        private static void NewGame(string hook)
        {
            Module.Log.LogInfo($"{hook} fired: forgetting save name '{Current}' (pending '{_pending}').");
            _pending = null;
            Current = null;
        }

        [HarmonyPatch(typeof(LoadWindow))]
        private static class LoadWindowPatches
        {
            [HarmonyPrefix, HarmonyPatch(nameof(LoadWindow.TryLoadSelected))]
            private static void Selected(SaveDataPanel panel)
            {
                try
                {
                    var info = panel?.SaveDataInfo;
                    if (info == null) return;
                    var name = info.FileName;
                    var header = info.HeaderData;
                    if (header != null && header.IsBackup && !string.IsNullOrEmpty(header.PrimeBackupsFileName))
                        name = header.PrimeBackupsFileName;
                    _pending = Normalize(name);
                }
                catch (Exception ex) { Module.Log.LogWarning($"Couldn't read the selected save name: {ex.Message}"); }
            }
        }

        // LoadWindow.Run is inlined into TryLoadSelected, so hook the coroutine's body instead.
        [HarmonyPatch]
        private static class LoadRunPatch
        {
            private static System.Reflection.MethodBase TargetMethod()
            {
                foreach (var t in typeof(LoadWindow).GetNestedTypes(AccessTools.all))
                    if (t.Name.Contains("Run") && t.Name.Contains("d__")) return AccessTools.Method(t, "MoveNext");
                throw new MissingMethodException("LoadWindow.Run coroutine not found");
            }

            private static void Prefix() => Commit("Loading save");
        }

        // One hook for both "loading finished" jobs (commit the save name, optional reset).
        [HarmonyPatch(typeof(SceneSaveService), nameof(SceneSaveService.FullyLoaded))]
        private static class LoadedPatch
        {
            private static void Postfix()
            {
                Commit("Save loaded");
                ResetOnLoad.Run();
            }
        }

        [HarmonyPatch]
        private static class NewGamePatches
        {
            [HarmonyPrefix, HarmonyPatch(typeof(LoadGame), nameof(LoadGame.LoadNewGame))]
            private static void LoadNewGame() => NewGame("LoadNewGame");

            [HarmonyPrefix, HarmonyPatch(typeof(SaveLoadManager), nameof(SaveLoadManager.TryLoadNewGame))]
            private static void TryLoadNewGame() => NewGame("TryLoadNewGame");
        }

        [HarmonyPatch(typeof(SaveWindow), nameof(SaveWindow.TryToSaveFile))]
        private static class ManualSavePatch
        {
            private static void Postfix(string fileName)
            {
                if (Multiplayer.IsGuest) return;   // a guest's manual save must not become the file the next hosted game writes to
                var name = Normalize(fileName);
                if (name == null || name == Current) return;
                Current = name;
                _pending = null;
                Module.Log.LogDebug($"Saved manually to '{name}' - this is now the current save.");
            }
        }
    }

    /// <summary>
    /// Optional "unstuck" after loading: the same calls as the game's Help menu buttons
    /// (HelpMenu.ResetPlayerState -> PlayerManager.ResetLocalPlayer, HelpMenu.ResetAnimalsState -> PetManager.ResetPetsState).
    /// Runs from SaveSlot's SceneSaveService.FullyLoaded postfix (the game's own "loading finished" moment).
    /// </summary>
    internal static class ResetOnLoad
    {
        internal static void Run()
        {
            if (!Module.ResetPositionsOnLoad.Value) return;
            try
            {
                var players = UnityEngine.Object.FindObjectOfType<PlayerManager>();
                var pets = UnityEngine.Object.FindObjectOfType<PetManager>();
                players?.ResetLocalPlayer();
                pets?.ResetPetsState();
                Module.Log.LogDebug($"Reset after loading: player {(players != null ? "done" : "skipped (no PlayerManager)")}, pets {(pets != null ? "done" : "skipped (no PetManager)")}.");
            }
            catch (Exception ex) { Module.Log.LogError($"Reset after loading failed: {ex}"); }
        }
    }
}
