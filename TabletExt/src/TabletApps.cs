using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace TabletExt
{
    /// <summary>Entry point for mods: <c>TabletApps.Register(MyPluginInfo.PLUGIN_GUID, "My App")</c>.</summary>
    public static class TabletApps
    {
        internal static readonly List<TabletApp> Apps = new();

        /// <summary>Registers (or returns the existing) app. Call from your plugin's Load(); later calls still work.</summary>
        public static TabletApp Register(string id, string title)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("App id is required.", nameof(id));
            var app = Apps.FirstOrDefault(a => a.Id == id);
            if (app != null) return app;
            app = new TabletApp(id, title);
            Apps.Add(app);
            Injector.AddToLiveTablet(app);
            return app;
        }

        /// <summary>All registered apps, in bar order.</summary>
        public static IReadOnlyList<TabletApp> All => Apps.OrderBy(a => a.SortOrder).ToList();

        internal static TabletApp? Find(string id) => Apps.FirstOrDefault(a => a.Id == id);
    }

    /// <summary>
    /// One tablet app: an icon button at the bottom of the app bar and a window that opens like the game's own apps.
    /// All setters return the app, so calls can be chained. Changes to icon / tooltip / background apply live.
    /// </summary>
    public sealed class TabletApp
    {
        public string Id { get; }
        private string _title;
        private Func<string>? _titleFn;
        private string _tooltip = "";
        private Func<string>? _tooltipFn;

        /// <summary>Window title (current language, if the app gave a translated title).</summary>
        public string Title => _titleFn != null ? Safe(_titleFn, _title) : _title;

        internal string TooltipText => _tooltipFn != null ? Safe(_tooltipFn, _tooltip) : _tooltip;

        private static string Safe(Func<string> fn, string fallback)
        {
            try { return fn() ?? fallback; }
            catch { return fallback; }
        }
        internal Sprite? IconSprite;
        internal Color IconTintColor = Color.white;
        internal bool ShowBackground = true;
        internal Color? BackgroundTint;
        internal bool ScrollContent;
        internal Vector4 Pad = new(60, 40, 60, 40); // left, top, right, bottom
        internal int SortOrder;
        internal bool IsVisible = true;

        internal Action<RectTransform>? Build;
        internal Action? Shown, Closed, Tick;

        internal TabletApp(string id, string title) { Id = id; _title = title; }

        /// <summary>The window's content area while the app is open, otherwise null.</summary>
        public RectTransform? Content { get; internal set; }
        public bool IsOpen => Content != null;

        internal GameObject? LiveWindow;

        // ------------------------------------------------------------ button

        /// <summary>Window title and default tooltip text.</summary>
        public TabletApp SetTitle(string title) { _title = title; _titleFn = null; Injector.Refresh(this); return this; }

        /// <summary>
        /// Translated window title: called again whenever the tablet is set up or any app opens, so it follows the
        /// game's language. E.g. <c>.SetTitle(() =&gt; Loc.T("Bank"))</c>.
        /// </summary>
        public TabletApp SetTitle(Func<string> title) { _titleFn = title; Injector.Refresh(this); return this; }

        /// <summary>Second line of the app button's tooltip.</summary>
        public TabletApp Tooltip(string description) { _tooltip = description ?? ""; _tooltipFn = null; Injector.Refresh(this); return this; }

        /// <summary>Translated tooltip, re-read like <see cref="SetTitle(Func{string})"/>.</summary>
        public TabletApp Tooltip(Func<string> description) { _tooltipFn = description; Injector.Refresh(this); return this; }

        /// <summary>Upper icon layer of the app button (the lower layer, the button itself, stays the game's).</summary>
        public TabletApp Icon(Sprite? sprite) { IconSprite = sprite; Injector.Refresh(this); return this; }

        /// <summary>Upper icon layer from a PNG/JPG file. Relative paths are resolved against BepInEx/plugins.</summary>
        public TabletApp Icon(string imagePath) => Icon(LoadSprite(imagePath));

        /// <summary>Upper icon layer from a game sprite, by asset name (first match among the given names).</summary>
        public TabletApp IconFromGame(params string[] spriteNames) => Icon(TabletUi.FindSprite(spriteNames));

        /// <summary>Tint of the upper icon layer.</summary>
        public TabletApp IconTint(Color color) { IconTintColor = color; Injector.Refresh(this); return this; }

        /// <summary>Position in the bar among TabletExt apps (lower = higher up). Default 0, then registration order.</summary>
        public TabletApp Order(int order) { SortOrder = order; return this; }

        /// <summary>
        /// Show or hide the app button (e.g. from a mod's on/off setting). Applies live; hiding also closes the app
        /// if it is open. Hidden apps stay registered, so showing them again needs no new Register call.
        /// </summary>
        public TabletApp Visible(bool visible)
        {
            IsVisible = visible;
            if (!visible) Injector.Close(this);
            Injector.ApplyVisible(this);
            return this;
        }

        // ------------------------------------------------------------ window

        /// <summary>Show or hide the window's background panel (the tablet frame stays).</summary>
        public TabletApp Background(bool show) { ShowBackground = show; Injector.ApplyBackground(this); return this; }

        /// <summary>Tint the background panel.</summary>
        public TabletApp BackgroundColor(Color color) { BackgroundTint = color; ShowBackground = true; Injector.ApplyBackground(this); return this; }

        /// <summary>Wrap the content in a mouse-wheel scroll view (content grows with its children).</summary>
        public TabletApp Scrollable(bool scroll = true) { ScrollContent = scroll; return this; }

        /// <summary>Inner padding of the content area, in pixels.</summary>
        public TabletApp Padding(float left, float top, float right, float bottom) { Pad = new Vector4(left, top, right, bottom); return this; }

        // ------------------------------------------------------------ lifecycle

        /// <summary>Build your UI into the content rect. Runs each time the window is created (the game rebuilds windows on open).</summary>
        public TabletApp OnBuild(Action<RectTransform> build) { Build = build; return this; }

        /// <summary>Runs every time the window becomes visible (after OnBuild).</summary>
        public TabletApp OnShow(Action shown) { Shown = shown; return this; }

        /// <summary>Runs every frame while the window is open.</summary>
        public TabletApp OnUpdate(Action tick) { Tick = tick; return this; }

        /// <summary>Runs when the window closes.</summary>
        public TabletApp OnClose(Action closed) { Closed = closed; return this; }

        /// <summary>Opens the app (as if its button was clicked). Needs an in-game tablet.</summary>
        public void Open() => Injector.Open(this);

        /// <summary>Closes the app if it is open.</summary>
        public void Close() => Injector.Close(this);

        // ------------------------------------------------------------ helpers

        private static Sprite? LoadSprite(string path)
        {
            try
            {
                if (!Path.IsPathRooted(path)) path = Path.Combine(BepInEx.Paths.PluginPath, path);
                if (!File.Exists(path)) { Plugin.Log.LogWarning($"Icon file not found: {path}"); return null; }
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path))) { Plugin.Log.LogWarning($"Icon file is not a PNG/JPG: {path}"); return null; }
                tex.filterMode = FilterMode.Bilinear;
                tex.hideFlags = HideFlags.HideAndDontSave;
                var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                s.hideFlags = HideFlags.HideAndDontSave;
                s.name = Path.GetFileNameWithoutExtension(path);
                return s;
            }
            catch (Exception ex) { Plugin.Log.LogError($"Loading icon '{path}' failed: {ex.Message}"); return null; }
        }
    }
}
