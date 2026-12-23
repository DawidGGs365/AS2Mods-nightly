using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

namespace NativeModUI
{
    /// <summary>
    /// Entry point for mods. Call <see cref="Register"/> once (typically in your plugin's <c>Load()</c>) and chain rows:
    /// <code>
    /// ModSettings.Register(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME)
    ///     .Toggle("Enabled", cfgEnabled)
    ///     .Slider("Speed", cfgSpeed, 0.5f, 5f, step: 0.5f);
    /// </code>
    /// Values are edited as a draft and written only when the player presses the native <b>Apply</b> button;
    /// <b>Reset to defaults</b> loads defaults into the draft. Leaving the tab discards unapplied edits (same as the game).
    /// </summary>
    public static class ModSettings
    {
        internal static readonly List<ModPage> Pages = new();

        /// <summary>Bumped on every registration change; open menus rebuild their rows when it differs.</summary>
        internal static int Version;

        /// <summary>
        /// Registers (or returns the already registered) section for a mod. <paramref name="id"/> should be your plugin GUID.
        /// Sections appear in registration order, each with a header showing <paramref name="title"/>.
        /// </summary>
        public static ModPage Register(string id, string title)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("id required", nameof(id));
            var page = Pages.FirstOrDefault(p => p.Id == id);
            if (page != null) return page;
            page = new ModPage(id, string.IsNullOrWhiteSpace(title) ? id : title);
            Pages.Add(page);
            Version++;
            return page;
        }

        /// <summary>Removes a mod's section (e.g. if your mod disables itself at runtime).</summary>
        public static void Unregister(string id)
        {
            if (Pages.RemoveAll(p => p.Id == id) > 0) Version++;
        }
    }

    /// <summary>One mod's section in the Mods tab. All methods return <c>this</c> for chaining.</summary>
    public sealed class ModPage
    {
        public string Id { get; }
        public string Title { get; }
        internal readonly List<RowDef> Rows = new();

        internal ModPage(string id, string title) { Id = id; Title = title; }

        private ModPage Add(RowDef def) { Rows.Add(def); ModSettings.Version++; return this; }

        // ---------------- header ----------------

        /// <summary>Extra sub-header inside your section (the mod title header is added automatically).</summary>
        public ModPage Header(string text) => Add(new HeaderDef(text));

        // ---------------- toggle ----------------

        public ModPage Toggle(string label, ConfigEntry<bool> entry)
        {
            Toggle(label, () => entry.Value, v => entry.Value = v, (bool)entry.DefaultValue);
            Rows[^1].Source = entry;
            return this;
        }

        public ModPage Toggle(string label, Func<bool> get, Action<bool> set, bool defaultValue)
            => Add(new ToggleDef(label, get, set, defaultValue));

        // ---------------- slider ----------------

        /// <param name="step">Snap increment; 0 = continuous.</param>
        /// <param name="format">.NET number format for the value box, e.g. "0.##" or "0%".</param>
        public ModPage Slider(string label, ConfigEntry<float> entry, float min, float max, float step = 0f, string format = "0.##")
            => Slider(label, () => entry.Value, v => entry.Value = v, (float)entry.DefaultValue, min, max, step, format);

        public ModPage Slider(string label, ConfigEntry<int> entry, int min, int max, int step = 1)
            => Add(new SliderDef(label, () => entry.Value, v => entry.Value = (int)Math.Round(v), (int)entry.DefaultValue, min, max, Math.Max(1, step), "0", true));

        public ModPage Slider(string label, Func<float> get, Action<float> set, float defaultValue, float min, float max, float step = 0f, string format = "0.##")
            => Add(new SliderDef(label, get, set, defaultValue, min, max, step, format, false));

        // ---------------- dropdown ----------------

        /// <summary>Dropdown over an enum config entry; option texts are the enum names.</summary>
        public ModPage Dropdown<TEnum>(string label, ConfigEntry<TEnum> entry) where TEnum : struct, Enum
        {
            var values = (TEnum[])Enum.GetValues(typeof(TEnum));
            var names = values.Select(v => v.ToString()).ToArray();
            return Dropdown(label,
                () => Math.Max(0, Array.IndexOf(values, entry.Value)),
                i => entry.Value = values[i],
                Math.Max(0, Array.IndexOf(values, (TEnum)entry.DefaultValue)),
                names);
        }

        /// <summary>Dropdown storing the selected index in an int config entry.</summary>
        public ModPage Dropdown(string label, ConfigEntry<int> entry, IReadOnlyList<string> options)
            => Dropdown(label, () => entry.Value, i => entry.Value = i, (int)entry.DefaultValue, options);

        /// <summary>Dropdown over a string config entry; the stored value is the option text.</summary>
        public ModPage Dropdown(string label, ConfigEntry<string> entry, IReadOnlyList<string> options)
            => Dropdown(label,
                () => Math.Max(0, IndexOf(options, entry.Value)),
                i => entry.Value = options[i],
                Math.Max(0, IndexOf(options, (string)entry.DefaultValue)),
                options);

        public ModPage Dropdown(string label, Func<int> get, Action<int> set, int defaultIndex, IReadOnlyList<string> options)
        {
            if (options == null || options.Count == 0) throw new ArgumentException("options required", nameof(options));
            return Add(new DropdownDef(label, get, set, defaultIndex, options.ToArray()));
        }

        // ---------------- text ----------------

        /// <param name="validate">Return an error message to reject the value (shown next to the label), or null to accept.</param>
        public ModPage Text(string label, ConfigEntry<string> entry, Func<string, string?>? validate = null, int maxLength = 64)
            => Text(label, () => entry.Value, v => entry.Value = v, (string)entry.DefaultValue, validate, maxLength);

        public ModPage Text(string label, Func<string> get, Action<string> set, string defaultValue, Func<string, string?>? validate = null, int maxLength = 64)
            => Add(new TextDef(label, get, set, defaultValue, validate, maxLength));

        // ---------------- button ----------------

        /// <summary>
        /// Immediate action (not part of Apply). <paramref name="onClick"/> may return a short status shown next to the label
        /// (e.g. "saved 12:00:01"), or null.
        /// </summary>
        public ModPage Button(string label, string buttonText, Func<string?> onClick)
            => Add(new ButtonDef(label, buttonText, onClick));

        public ModPage Button(string label, string buttonText, Action onClick)
            => Button(label, buttonText, () => { onClick(); return null; });

        // ---------------- conditions ----------------

        /// <summary>
        /// Greys out the row added last (not editable) unless the toggle row bound to <paramref name="toggle"/> is
        /// <paramref name="value"/>. Follows the toggle's unapplied edit live. If that toggle isn't in the Mods tab,
        /// its saved value is used.
        /// </summary>
        public ModPage EnabledWhen(ConfigEntry<bool> toggle, bool value = true)
        {
            if (Rows.Count == 0) throw new InvalidOperationException("EnabledWhen applies to the previous row; add a row first.");
            Rows[^1].EnableSource = toggle;
            Rows[^1].EnableValue = value;
            ModSettings.Version++;
            return this;
        }

        /// <summary>
        /// Live label for the row added last: re-read every time the Mods tab is shown, e.g. to include a value that
        /// depends on the loaded game. The label given when the row was added is the fallback (and the log name).
        /// </summary>
        public ModPage Label(Func<string> label)
        {
            if (Rows.Count == 0) throw new InvalidOperationException("Label applies to the previous row; add a row first.");
            Rows[^1].LabelFn = label;
            ModSettings.Version++;
            return this;
        }

        private static int IndexOf(IReadOnlyList<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == value) return i;
            return -1;
        }
    }

    // ---------------- row definitions (data only; UI lives in Rows.cs) ----------------

    internal abstract record RowDef(string Label)
    {
        /// <summary>Config entry this row edits (toggles only, for <see cref="ModPage.EnabledWhen"/>).</summary>
        internal object? Source { get; set; }
        internal ConfigEntry<bool>? EnableSource { get; set; }
        internal bool EnableValue { get; set; }
        internal Func<string>? LabelFn { get; set; }
    }
    internal sealed record HeaderDef(string Text) : RowDef(Text);
    internal sealed record ToggleDef(string Label, Func<bool> Get, Action<bool> Set, bool Default) : RowDef(Label);
    internal sealed record SliderDef(string Label, Func<float> Get, Action<float> Set, float Default, float Min, float Max, float Step, string Format, bool Whole) : RowDef(Label);
    internal sealed record DropdownDef(string Label, Func<int> Get, Action<int> Set, int Default, string[] Options) : RowDef(Label);
    internal sealed record TextDef(string Label, Func<string> Get, Action<string> Set, string Default, Func<string, string?>? Validate, int MaxLength) : RowDef(Label);
    internal sealed record ButtonDef(string Label, string ButtonText, Func<string?> OnClick) : RowDef(Label);
}
