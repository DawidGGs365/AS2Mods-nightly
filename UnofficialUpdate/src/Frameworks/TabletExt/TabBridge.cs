using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace UnofficialUpdate.TabletExt
{
    /// <summary>Marks a <see cref="TabletApp"/> method that <see cref="TabBridge"/> replays on the standalone's app.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class ForwardedAttribute : Attribute { }

    /// <summary>
    /// Other mods may ship against the standalone TabletExt.dll. When it is installed, two tablet frameworks would each add a
    /// scroll view, buttons and window patches. Instead the plugin's apps are registered in the standalone's TabletApps, and every
    /// [Forwarded] call on one of our apps <see cref="TabletApp"/> is replayed on its standalone twin by reflection (same Unity / BCL
    /// types on both sides: RectTransform, Sprite, Color, Action, Func). The embedded Injector then stays idle.
    /// Every method is looked up before anything is registered: if the standalone is too old to have one of them, nothing is
    /// forwarded and the plugin shows its apps itself, next to the standalone's (different app ids, the scroll view is shared).
    /// </summary>
    internal static class TabBridge
    {
        /// <summary>Plugin GUID of the standalone TabletExt.dll.</summary>
        internal const string StandaloneGuid = "com.dawidggs.tabletext";

        /// <summary>True when the standalone hosts the plugin's apps.</summary>
        internal static bool Active { get; private set; }

        private static MethodInfo _register = null!;
        private static PropertyInfo _content = null!;
        private static readonly Dictionary<RuntimeMethodHandle, MethodInfo> Methods = new();

        /// <summary>Called once from <see cref="Module.Init"/>, before any app is registered.</summary>
        internal static bool TryAttach()
        {
            try
            {
                if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(StandaloneGuid, out var info) || info.Instance == null) return false;
                var asm = info.Instance.GetType().Assembly;
                var appsType = asm.GetType("TabletExt.TabletApps");
                var appType = asm.GetType("TabletExt.TabletApp");

                var missing = new List<string>();
                var register = appsType?.GetMethod("Register", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(string) }, null);
                if (register == null || register.ReturnType != appType) missing.Add("TabletApps.Register(String, String)");
                var content = appType?.GetProperty("Content", BindingFlags.Public | BindingFlags.Instance);
                if (content == null || content.PropertyType != typeof(RectTransform)) missing.Add("TabletApp.Content");

                var map = new Dictionary<RuntimeMethodHandle, MethodInfo>();
                foreach (var ours in typeof(TabletApp).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (ours.GetCustomAttribute<ForwardedAttribute>() == null) continue;
                    var types = ours.GetParameters().Select(p => p.ParameterType).ToArray();
                    var theirs = appType?.GetMethod(ours.Name, BindingFlags.Public | BindingFlags.Instance, null, types, null);
                    if (theirs == null) missing.Add($"TabletApp.{ours.Name}({string.Join(", ", types.Select(t => t.Name))})");
                    else map[ours.MethodHandle] = theirs;
                }

                if (missing.Count > 0)
                {
                    Module.Log.LogWarning($"Standalone TabletExt {info.Metadata.Version} lacks {string.Join(", ", missing)}: " +
                                         "the plugin shows its own tablet apps. Update TabletExt.dll to have them in one place.");
                    return false;
                }

                _register = register!;
                _content = content!;
                foreach (var kv in map) Methods[kv.Key] = kv.Value;
                Active = true;
                Module.Log.LogInfo($"Standalone TabletExt {info.Metadata.Version} found: the plugin's tablet apps are hosted by it.");
                return true;
            }
            catch (Exception e)
            {
                Module.Log.LogError("Couldn't attach to the standalone TabletExt, the plugin shows its own tablet apps: " + e.Message);
                return false;
            }
        }

        /// <summary>The standalone's app with this id (registered there if new).</summary>
        internal static object Register(string id, string title) => _register.Invoke(null, new object[] { id, title })!;

        /// <summary>Replays a [Forwarded] call of one of our apps on its standalone twin.</summary>
        internal static void Call(object remote, MethodBase ours, params object?[] args)
        {
            try { Methods[ours.MethodHandle].Invoke(remote, args); }
            catch (TargetInvocationException e) { Module.Log.LogError($"TabletApp.{ours.Name} in the standalone TabletExt failed: {e.InnerException?.Message}"); }
        }

        internal static RectTransform? Content(object remote) => (RectTransform?)_content.GetValue(remote);
    }
}
