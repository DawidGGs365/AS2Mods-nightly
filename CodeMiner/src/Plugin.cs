using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace CodeMiner
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public class Plugin : BasePlugin
    {
        internal static new ManualLogSource Log = null!;
        internal static ConfigEntry<KeyCode> Hotkey = null!;

        internal static ConfigEntry<bool> AutoDump = null!;
        internal static string DumpDir = "";

        public override void Load()
        {
            Log = base.Log;
            Hotkey = Config.Bind("General", "Hotkey", KeyCode.F9, "Key that opens / closes the Code Miner window.");
            AutoDump = Config.Bind("Data", "AutoDump", true, "Dump game data 15 s after each scene load. F10 dumps either way.");
            DumpDir = Path.Combine(BepInEx.Paths.BepInExRootPath, "DataMiner");
            Directory.CreateDirectory(DumpDir);
            AddComponent<MinerBehaviour>();
            AddComponent<DataDumpBehaviour>();
            Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded. Press {Hotkey.Value} to open.");
        }
    }

    /// <summary>Thin injected MonoBehaviour; all logic lives in the managed <see cref="MinerUi"/>.</summary>
    public class MinerBehaviour : MonoBehaviour
    {
        public MinerBehaviour(IntPtr ptr) : base(ptr) { }

        private MinerUi? _ui;

        private void Update()
        {
            try { _ui?.Tick(); }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
        }

        private void OnGUI()
        {
            try { (_ui ??= new MinerUi()).OnGUI(); }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
        }
    }
}
