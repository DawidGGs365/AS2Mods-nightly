using BepInEx.Logging;

#pragma warning disable CS0109   // "new" hides BasePlugin.Log in the standalone build; the Unofficial Update build has no base class

namespace NativeModUI
{
    /// <summary>Start-up shared by the standalone plugin (Plugin.cs) and the Unofficial Update pack, which embeds the framework.</summary>
    public partial class Plugin
    {
        /// <summary>Use this in <c>[BepInDependency(NativeModUI.Plugin.Guid)]</c>.</summary>
        public const string Guid = MyPluginInfo.PLUGIN_GUID;
        public const string Version = MyPluginInfo.PLUGIN_VERSION;

        internal static new ManualLogSource Log = null!;

        internal static void Init(ManualLogSource log) => Log = log;
    }
}
