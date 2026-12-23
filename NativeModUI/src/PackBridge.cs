#if PACK
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;

namespace NativeModUI
{
    /// <summary>
    /// Unofficial Update embeds this framework. Other mods (Autosave Tools, Free Camera, Radio Memory...) still need the standalone
    /// NativeModUI.dll; when it is installed the pack must not add a second "Mods" tab. Instead every page registered here is
    /// replayed, row by row, into the standalone's ModSettings by reflection (same BepInEx ConfigEntry and delegate types on
    /// both sides), and this copy's MenuInjector stays idle. Without the standalone the embedded copy shows the Mods tab itself.
    /// </summary>
    internal static class PackBridge
    {
        internal static bool Forwarded { get; private set; }

        /// <summary>Call once every page has its rows (after the modules started). True when the standalone took them.</summary>
        internal static bool TryForward()
        {
            if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(Plugin.Guid, out var info) || info.Instance == null) return false;
            var asm = info.Instance.GetType().Assembly;
            var settings = asm.GetType("NativeModUI.ModSettings");
            var register = settings?.GetMethod("Register", new[] { typeof(string), typeof(string) });
            if (register == null) { Plugin.Log.LogWarning("Standalone NativeModUI has no ModSettings.Register: the pack keeps its own Mods tab."); return false; }

            foreach (var page in ModSettings.Pages)
            {
                var ext = register.Invoke(null, new object[] { page.Id, page.Title })!;
                var t = ext.GetType();
                foreach (var row in page.Rows)
                {
                    switch (row)
                    {
                        case HeaderDef h: Call(t, ext, "Header", h.Text); break;
                        case ToggleDef g when row.Source is ConfigEntry<bool> e: Call(t, ext, "Toggle", g.Label, e); break;
                        case ToggleDef g: Call(t, ext, "Toggle", g.Label, g.Get, g.Set, g.Default); break;
                        case SliderDef s: Call(t, ext, "Slider", s.Label, s.Get, s.Set, s.Default, s.Min, s.Max, s.Step, s.Format); break;
                        case DropdownDef d: Call(t, ext, "Dropdown", d.Label, d.Get, d.Set, d.Default, (IReadOnlyList<string>)d.Options); break;
                        case TextDef x: Call(t, ext, "Text", x.Label, x.Get, x.Set, x.Default, x.Validate, x.MaxLength); break;
                        case ButtonDef b: Call(t, ext, "Button", b.Label, b.ButtonText, b.OnClick); break;
                    }
                    if (row.EnableSource != null) Call(t, ext, "EnabledWhen", row.EnableSource, row.EnableValue);
                    if (row.LabelFn != null) Call(t, ext, "Label", row.LabelFn);
                }
            }
            Forwarded = true;
            return true;
        }

        /// <summary>Invokes the public ModPage overload whose parameter types match the arguments exactly.</summary>
        private static void Call(Type t, object target, string name, params object?[] args)
        {
            var m = t.GetMethods(BindingFlags.Public | BindingFlags.Instance).FirstOrDefault(m =>
            {
                if (m.Name != name || m.IsGenericMethodDefinition) return false;
                var ps = m.GetParameters();
                if (ps.Length != args.Length) return false;
                for (int i = 0; i < ps.Length; i++)
                    if (args[i] == null ? ps[i].ParameterType.IsValueType : !ps[i].ParameterType.IsInstanceOfType(args[i])) return false;
                return true;
            });
            if (m == null) throw new MissingMethodException($"ModPage.{name}({string.Join(", ", args.Select(a => a?.GetType().Name ?? "null"))})");
            m.Invoke(target, args);
        }
    }
}
#endif
