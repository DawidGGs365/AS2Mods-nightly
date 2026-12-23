using System;
using HarmonyLib;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.AutosaveTools
{
    /// <summary>
    /// Shared by both pause-menu quit buttons (QuitGameFromPauseMenu = "Quit to desktop", StopServer = "Quit to main menu").
    /// From disassembly both are the same code:
    ///   OnStopServerClick() => _modalWindowManager.CreateModalWindowYesNo(OnModalConfirm, OnModalDecline, GetModalTitle(), GetModalDescription());
    ///   GetModalDescription(): not hosting -> _areYouSureQuit, hosting alone -> ...Single, hosting with guests -> ...Multi
    ///   OnModalConfirm()    => StartCoroutine(StopServerAndQuit / StopServerAndGoMainMenu())
    /// We open the same modal; the text depends on the multiplayer state:
    ///   alone (or single player)  "All changes will be saved automatically."
    ///   host with guests          the game's own "players will be disconnected" text + the line above
    ///   guest                     the game's own text + "Autosave unavailable" (and no save is made)
    /// On "Yes" the host saves, then the game's OnModalConfirm runs. If the save fails, the game's own warning is shown
    /// so leaving stays the user's call.
    /// </summary>
    internal static class QuitFlow
    {
        internal const string QuitDescription = "All changes will be saved automatically.";
        internal const string GuestNote = "You're currently in a multiplayer game. Autosave unavailable.";

        /// <summary>Raw-saves the running game. False if there is no game, saving is blocked, we are a guest or the write failed.</summary>
        internal static bool TrySave(string what)
        {
            try
            {
                var auto = Object.FindObjectOfType<AutoSave>();
                bool saved = auto != null && RawSave.Perform(auto);
                if (saved) Module.Log.LogDebug($"Saved before {what}.");
                return saved;
            }
            catch (Exception ex)
            {
                Module.Log.LogError($"Save before {what} failed: {ex}");
                return false;
            }
        }

        /// <summary>Opens the yes/no dialog. False if it couldn't (the caller then lets the game's own dialog open).</summary>
        internal static bool Show(ModalWindowManager? modal, string title, string gameText, bool alone, string what, Action leave)
        {
            if (modal == null) return false;
            bool guest = Multiplayer.IsGuest;

            string text = guest ? gameText + "\n\n" + Loc.T(GuestNote)
                        : alone ? Loc.T(QuitDescription)
                        : gameText + "\n\n" + Loc.T(QuitDescription);

            Action confirm = guest
                ? leave   // nothing to save as a guest
                : () =>
                {
                    if (TrySave(what)) { leave(); return; }

                    Module.Log.LogWarning($"Save before {what} failed or was blocked - asking whether to leave anyway.");
                    modal.CreateModalWindowYesNo(
                        (Action)(() => leave()),
                        (Action)(() => { }),
                        Loc.T("Couldn't save the game"),
                        gameText);   // the game's own "are you sure / progress will be lost" text
                };

            modal.CreateModalWindowYesNo(
                (Action)(() => confirm()),
                (Action)(() => { }),
                title,
                text);
            return true;
        }
    }

    /// <summary>Pause menu "Quit to desktop".</summary>
    [HarmonyPatch(typeof(QuitGameFromPauseMenu), nameof(QuitGameFromPauseMenu.OnStopServerClick))]
    public static class Patch_QuitToDesktop
    {
        [HarmonyPrefix]
        public static bool Prefix(QuitGameFromPauseMenu __instance)
        {
            if (!Module.SaveOnQuit.Value) return true;
            try
            {
                var quit = __instance;
                bool alone = true;
                try { alone = quit._aloneOnServer; } catch { }
                return !QuitFlow.Show(quit._modalWindowManager, quit.GetModalTitle(), quit.GetModalDescription(), alone,
                    "quitting to desktop", () => quit.OnModalConfirm());
            }
            catch (Exception ex)
            {
                Module.Log.LogError($"Quit dialog patch failed, using the game's dialog: {ex}");
                return true;
            }
        }
    }

    /// <summary>Pause menu "Quit to main menu" (StopServer, a clone of QuitGameFromPauseMenu).</summary>
    [HarmonyPatch(typeof(StopServer), nameof(StopServer.OnStopServerClick))]
    public static class Patch_QuitToMainMenu
    {
        [HarmonyPrefix]
        public static bool Prefix(StopServer __instance)
        {
            if (!Module.SaveOnQuit.Value) return true;
            try
            {
                var stop = __instance;
                bool alone = true;
                try { alone = stop._aloneOnServer; } catch { }
                return !QuitFlow.Show(stop._modalWindowManager, stop.GetModalTitle(), stop.GetModalDescription(), alone,
                    "quitting to the main menu", () => stop.OnModalConfirm());
            }
            catch (Exception ex)
            {
                Module.Log.LogError($"Main menu dialog patch failed, using the game's dialog: {ex}");
                return true;
            }
        }
    }
}
