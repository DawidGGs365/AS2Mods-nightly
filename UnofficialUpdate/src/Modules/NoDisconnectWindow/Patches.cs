using HarmonyLib;
using Mirror;
using UnityEngine.SceneManagement;

namespace UnofficialUpdate.NoDisconnectWindow;

// How the game decides to show "connection lost" (from GameAssembly disassembly):
//
//   CustomNetworkManager.OnClientDisconnect():  IsDisconnected = true; ClientOnDisconnected?.Invoke();
//   DisconnectWindow.CustomAwake():             CustomNetworkManager.ClientOnDisconnected += HandleClientOnDisconnected;
//   DisconnectWindow.OnStopClient():            if (!_properlyClosed) HandleClientOnDisconnected();
//   ClientReadyStartCheck.Start/CustomStart():  if (!NetworkServer.active && manager.IsDisconnected) HandleClientOnDisconnected();
//   DisconnectWindow.HandleClientOnDisconnected(): ModalWindowManager.CreateModalWindowConfirm(GoToMainMenu, "connection lost"...)
//
// _properlyClosed is only set by ServerProperlyClosed(), which nothing in the game ever calls. So EVERY stop of the
// local client is treated as a lost connection, including the host's own client being stopped/restarted during
// scene transitions (Mirror's StopHost stops the client while the server is still running). Vanilla usually gets
// away with it on timing; with BepInEx loaded the window survives the transition and blocks the screen.
//
// All three paths end in HandleClientOnDisconnected, so this one prefix decides:
//   - this machine is the server (single player is always a host): a host cannot lose its connection to itself -> suppress
//   - the application is quitting -> suppress
//   - otherwise (we are a client and really lost the host) -> let the game show its window
[HarmonyPatch(typeof(DisconnectWindow), nameof(DisconnectWindow.HandleClientOnDisconnected))]
public static class Patch_HandleClientOnDisconnected
{
    internal static bool Quitting;

    [HarmonyPrefix]
    public static bool Prefix()
    {
        bool hosting = NetworkServer.active;
        string state = $"server.active={hosting} client.active={NetworkClient.active} client.connected={NetworkClient.isConnected} " +
                       $"client.ready={NetworkClient.ready} quitting={Quitting} scene='{SceneManager.GetActiveScene().name}'";

        if (hosting || Quitting)
        {
            Module.Log.LogInfo($"Suppressed false 'connection lost' window ({(Quitting ? "quitting" : "we are the host")}). {state}");
            // Unity writes a stack trace for this into Player.log, showing which game path fired it.
            Module.Log.LogWarning($"[NoDisconnectWindow] suppressed HandleClientOnDisconnected: {state}");
            return false;
        }

        Module.Log.LogInfo($"Real disconnect from host - showing the game's window. {state}");
        return true;
    }
}

[HarmonyPatch(typeof(CustomNetworkManager), "OnApplicationQuit")]
public static class Patch_OnApplicationQuit
{
    [HarmonyPrefix]
    public static void Prefix() => Patch_HandleClientOnDisconnected.Quitting = true;
}
