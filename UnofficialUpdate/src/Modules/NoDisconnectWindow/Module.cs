using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace UnofficialUpdate.NoDisconnectWindow;

/// <summary>Suppresses false "connection lost" windows while hosting; real disconnects still show.</summary>
internal static class Module
{
    internal static ModLog Log => Plugin.SharedLog;
}
