using System;
using System.IO;
using System.Linq;

namespace UnofficialUpdate.AutosaveTools
{
    /// <summary>
    /// Writes a save straight through SaveLoadManager.SaveDataToFile(name, scene, isBackup:false),
    /// bypassing AutoSave's own file-name / rotation / backup logic.
    /// </summary>
    public static class RawSave
    {
        private static bool _busy;

        public static bool Perform(AutoSave auto)
        {
            // A guest only holds a copy of the host's world: never write it into a local save.
            if (Multiplayer.IsGuest)
            {
                Module.Log.LogDebug("RawSave: you are a guest in someone else's game, not writing a save.");
                return false;
            }
            if (_busy) return false;
            _busy = true;
            try
            {
                var manager = auto._saveLoadManager;
                var scene = auto._sceneServiceLocator;

                if (manager == null || scene == null)
                {
                    Module.Log.LogWarning("RawSave: SaveLoadManager or SceneSaveService not ready, skipping.");
                    return false;
                }
                if (manager.IsSaveBlocked)
                {
                    Module.Log.LogDebug("RawSave: saving is blocked by the game right now, skipping.");
                    Notify(auto, auto._cantSaveAtThisMomentNotification);
                    return false;
                }

                string name = SaveSlot.Target;
                string path = manager.GetFilePath(name, false);

                if (Module.DebugLogging.Value) Snapshot("before", path);
                // Same call the game's own Save window makes (SaveWindow.TryToSaveFile):
                // SaveDataToFile(fileName, SceneSaveService, isBackup:false). The header is built from the
                // scene with all IDs = 0, so the file is a normal manual save (not autosave/quicksave/backup).
                bool ok = manager.SaveDataToFile(name, scene, false);
                if (Module.DebugLogging.Value)
                {
                    Snapshot("after", path);
                    LogHeaders(manager, name);
                }

                if (ok) Module.Log.LogDebug($"RawSave '{name}' -> OK ({path})");
                else Module.Log.LogWarning($"RawSave '{name}' FAILED ({path})");
                Notify(auto, ok ? auto._autoSavePerformedNotification : auto._couldntSaveNotification);
                return ok;
            }
            catch (Exception ex)
            {
                Module.Log.LogError($"RawSave failed: {ex}");
                return false;
            }
            finally
            {
                _busy = false;
            }
        }

        // Shows the same popup AutoSave.TrySave shows: _notificationsSystem.SendNotification(notificationSO, null).
        // INotificationData is a separate wrapper class in interop, so wrap the SO's native pointer.
        private static void Notify(AutoSave auto, NotificationDataSO? data)
        {
            if (!Module.ShowSaveNotification.Value) return;
            try
            {
                var system = auto._notificationsSystem;
                if (system == null || data == null) return;
                system.SendNotification(new INotificationData(data.Pointer), null);
            }
            catch (Exception ex) { Module.Log.LogWarning($"Save notification failed: {ex.Message}"); }
        }

        // Logs the header flags of the save we just wrote, so we can see whether the game
        // still tags it as an autosave / gives it backup IDs.
        private static void LogHeaders(SaveLoadManager manager, string name)
        {
            try
            {
                var all = manager.GetAllSaves();
                for (int i = 0; i < all.Count; i++)
                {
                    var info = all[i];
                    if (info == null || info.FileName == null || !info.FileName.Contains(name)) continue;
                    var h = info.HeaderData;
                    Module.Log.LogDebug(h == null
                        ? $"Header of '{info.FileName}': <null>"
                        : $"Header of '{info.FileName}': IsAutoSave={h.IsAutoSave} IsQuickSave={h.IsQuickSave} IsBackup={h.IsBackup} " +
                          $"AutoSaveID={h.AutoSaveID} QuickSaveID={h.QuickSaveID} BackupID={h.BackupID} PrimeBackupsFileName='{h.PrimeBackupsFileName}'");
                }
            }
            catch (Exception ex) { Module.Log.LogWarning($"LogHeaders failed: {ex.Message}"); }
        }

        // Logs what is on disk around the save path, so you can see which call creates leftovers.
        private static void Snapshot(string label, string savePath)
        {
            try
            {
                string? dir = Path.GetDirectoryName(savePath);
                string? root = dir != null ? Path.GetDirectoryName(dir) : null;
                if (root == null || !Directory.Exists(root)) { Module.Log.LogDebug($"[{label}] root not found for {savePath}"); return; }

                var entries = Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
                    .Take(200)
                    .Select(p =>
                    {
                        bool isDir = Directory.Exists(p);
                        long size = isDir ? 0 : new FileInfo(p).Length;
                        return $"{(isDir ? "[D]" : "[F]")} {Path.GetRelativePath(root, p)} {(isDir ? "" : size / 1024 + " KB")}";
                    });
                Module.Log.LogDebug($"[{label}] contents of {root}:\n  " + string.Join("\n  ", entries));
            }
            catch (Exception ex) { Module.Log.LogWarning($"Snapshot failed: {ex.Message}"); }
        }
    }
}
