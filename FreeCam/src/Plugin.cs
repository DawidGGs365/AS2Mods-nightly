using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using NativeModUI;
using UnityEngine;

namespace FreeCam
{
    /// <summary>
    /// Free camera: press the toggle key to detach the camera from the player and fly around.
    /// The game's Cinemachine brain is paused and the player is frozen while flying; everything is restored on exit.
    /// </summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(NativeModUI.Plugin.Guid)]
    public class Plugin : BasePlugin
    {
        internal static new ManualLogSource Log = null!;
        internal static ConfigEntry<UnityEngine.InputSystem.Key> ToggleKey = null!;
        internal static ConfigEntry<float> Speed = null!;
        internal static ConfigEntry<float> Sensitivity = null!;

        public override void Load()
        {
            Log = base.Log;
            ToggleKey = Config.Bind("General", "ToggleKey", UnityEngine.InputSystem.Key.F7, "Key that turns the free camera on and off.");
            Speed = Config.Bind("General", "FlySpeed", 4f,
                new ConfigDescription("Flying speed in metres per second (Shift = 4x faster, Alt = 4x slower, mouse wheel adjusts while flying).", new AcceptableValueRange<float>(0.5f, 20f)));
            Sensitivity = Config.Bind("General", "MouseSensitivity", 1f,
                new ConfigDescription("Mouse look sensitivity.", new AcceptableValueRange<float>(0.1f, 3f)));

            ModSettings.Register(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME)
                .Slider("Fly speed", Speed, 0.5f, 20f, 0.5f, "0.0 m/s")
                .Slider("Mouse sensitivity", Sensitivity, 0.1f, 3f, 0.05f, "0.00x");

            new Harmony(MyPluginInfo.PLUGIN_GUID).PatchAll();

            ClassInjector.RegisterTypeInIl2Cpp<FreeCamDriver>();
            var go = new GameObject("FreeCam Driver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<FreeCamDriver>();

            Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded ({ToggleKey.Value} to toggle).");
        }
    }
}
