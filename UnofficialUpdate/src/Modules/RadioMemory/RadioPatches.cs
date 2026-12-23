using System;
using HarmonyLib;
using Mirror;

namespace UnofficialUpdate.RadioMemory
{
    /// <summary>
    /// Radio internals (GameAssembly disassembly):
    ///   _currentStationID / _isRadioOn are Mirror SyncVars and are not part of the save.
    ///   Radio.Awake subscribes OnSettingsInitialized to SettingsInitializerGame; it runs once the scene's settings are in
    ///   and does ServerChangeRadioStation() (station = (id + 1) % count, so a fresh radio always lands on station 1)
    ///   followed by ServerToggleRadio() (on).
    ///   Next / previous (MP3 widget, radio interaction) only move the SyncVar; its hook ClientHandleStationIDChanged
    ///   mutes every station and unmutes the new one, on the host as well.
    /// So: remember the station from the hook (by name, robust to list order; kept in the save, see SaveEntry), and right after
    /// OnSettingsInitialized (or once the save's station is read, whichever is later) set the
    /// SyncVar to the remembered station through its generated setter, which runs the same hook.
    /// </summary>
    [HarmonyPatch(typeof(Radio))]
    internal static class RadioPatches
    {
        private static bool _starting;

        [HarmonyPrefix, HarmonyPatch("OnSettingsInitialized")]
        private static void StartPrefix() => _starting = true;

        [HarmonyPostfix, HarmonyPatch("OnSettingsInitialized")]
        private static void StartPostfix(Radio __instance)
        {
            try { Restore(__instance); }
            catch (Exception e) { Module.Log.LogError($"Restoring the radio station failed: {e}"); }
            finally { _starting = false; }
        }

        [HarmonyPostfix, HarmonyPatch("ClientHandleStationIDChanged")]
        private static void StationChanged(Radio __instance, int newValue)
        {
            if (_starting || !Module.Enabled.Value) return;   // the game's own start-up pick isn't the player's choice
            try
            {
                var name = NameOf(__instance, newValue);
                if (!string.IsNullOrEmpty(name)) SaveEntry.Station = name;
            }
            catch (Exception e) { Module.Log.LogWarning($"Couldn't remember the radio station: {e.Message}"); }
        }

        internal static void Restore(Radio radio)
        {
            var wanted = SaveEntry.Station;
            if (!Module.Enabled.Value || string.IsNullOrEmpty(wanted) || !NetworkServer.active) return;
            var list = radio.radioStations;
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (NameOf(radio, i) != wanted) continue;
                if (radio.Network_currentStationID != i) radio.Network_currentStationID = i;
                Module.Log.LogDebug($"Radio tuned back to '{wanted}'.");
                return;
            }
            Module.Log.LogDebug($"Remembered station '{wanted}' isn't on this radio - left the game's pick.");
        }

        private static string? NameOf(Radio radio, int index)
        {
            var list = radio.radioStations;
            if (list == null || index < 0 || index >= list.Count) return null;
            var st = list[index];
            return st != null ? st.RadioStationName : null;
        }
    }
}
