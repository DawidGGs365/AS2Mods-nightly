using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;

namespace UnofficialUpdate.NativeModUI
{
    /// <summary>
    /// Unofficial Update embeds this framework. Mods outside Unofficial Update (Free Camera...) may still need the standalone
    /// NativeModUI.dll; when it is installed the plugin must not add a second "Mods" tab. Instead every page registered here is
    /// replayed, row by row, into the standalone's ModSettings by reflection (same BepInEx ConfigEntry and delegate types on
    /// both sides), and this copy's MenuInjector stays idle. Without the standalone the embedded copy shows the Mods tab itself.
    /// </summary>
    internal static class NatUiBridge
    {
        internal static bool Forwarded { get; private set; }

        /// <summary>
        /// Call once every page has its rows (after the modules started). True when the standalone took them.
        /// Every call is resolved first: if the standalone is too old for one of the plugin's rows, nothing is registered
        /// there (no half-copied page) and the plugin shows its own Mods tab.
        /// </summary>
        internal static bool TryForward()
        {
            if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(Module.StandaloneGuid, out var info) || info.Instance == null) return false;
            var asm = info.Instance.GetType().Assembly;
            var settings = asm.GetType("NativeModUI.ModSettings");
            var register = settings?.GetMethod("Register", new[] { typeof(string), typeof(string) });
            if (register == null) { Module.Log.LogWarning("Standalone NativeModUI has no ModSettings.Register: the plugin keeps its own Mods tab."); return false; }
            var pageType = register.ReturnType;

            // 1. plan: (page, calls) with every method looked up on the standalone's ModPage
            var plan = new List<(ModPage Page, List<(MethodInfo Method, object?[] Args)> Calls)>();
            var missing = new HashSet<string>();
            foreach (var page in ModSettings.Pages)
            {
                var calls = new List<(MethodInfo, object?[])>();
                void Add(string name, params object?[] args)
                {
                    var m = Find(pageType, name, args);
                    if (m == null) missing.Add($"ModPage.{name}({string.Join(", ", args.Select(a => a?.GetType().Name ?? "null"))})");
                    else calls.Add((m, args));
                }
                foreach (var row in page.Rows)
                {
                    switch (row)
                    {
                        case HeaderDef h: Add("Header", h.Text); break;
                        case ToggleDef g when row.Source is ConfigEntry<bool> e: Add("Toggle", g.Label, e); break;
                        case ToggleDef g: Add("Toggle", g.Label, g.Get, g.Set, g.Default); break;
                        case SliderDef s: Add("Slider", s.Label, s.Get, s.Set, s.Default, s.Min, s.Max, s.Step, s.Format); break;
                        case DropdownDef d: Add("Dropdown", d.Label, d.Get, d.Set, d.Default, (IReadOnlyList<string>)d.Options); break;
                        case TextDef x: Add("Text", x.Label, x.Get, x.Set, x.Default, x.Validate, x.MaxLength); break;
                        case ButtonDef b: Add("Button", b.Label, b.ButtonText, b.OnClick); break;
                        default: missing.Add("row type " + row.GetType().Name); break;
                    }
                    if (row.EnableSource != null) Add("EnabledWhen", row.EnableSource, row.EnableValue);
                    if (row.LabelFn != null) Add("Label", row.LabelFn);
                }
                plan.Add((page, calls));
            }
            if (missing.Count > 0)
            {
                Module.Log.LogWarning($"Standalone NativeModUI {info.Metadata.Version} lacks {string.Join(", ", missing)}: " +
                                     "the plugin keeps its own Mods tab. Update NativeModUI.dll to have one tab.");
                return false;
            }

            // 2. apply
            foreach (var (page, calls) in plan)
            {
                var ext = register.Invoke(null, new object[] { page.Id, page.Title })!;
                foreach (var (m, args) in calls) m.Invoke(ext, args);
            }
            Forwarded = true;
            return true;
        }

        /// <summary>The public ModPage overload whose parameter types match the arguments exactly, or null.</summary>
        private static MethodInfo? Find(Type t, string name, object?[] args) =>
            t.GetMethods(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(m =>
            {
                if (m.Name != name || m.IsGenericMethodDefinition) return false;
                var ps = m.GetParameters();
                if (ps.Length != args.Length) return false;
                for (int i = 0; i < ps.Length; i++)
                    if (args[i] == null ? ps[i].ParameterType.IsValueType : !ps[i].ParameterType.IsInstanceOfType(args[i])) return false;
                return true;
            });
    }
}
