using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

#pragma warning disable CS0109   // "new" hides BasePlugin.Log in the standalone build; the Unofficial Update build has no base class

namespace NoDisconnectWindow;

/// <summary>Start-up shared by the standalone plugin (Plugin.cs) and the Unofficial Update pack.</summary>
public partial class Plugin
{
    internal static new ManualLogSource Log = null!;

    internal static void Init(BasePlugin host) => Log = host.Log;
}
