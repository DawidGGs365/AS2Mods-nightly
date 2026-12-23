using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnofficialUpdate.TabletExt
{
    /// <summary>Entry point for modules: <c>TabletApps.Register(Module.Id, "My App")</c>, Id being the module's stable app id.</summary>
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
            if (TabBridge.Active) app.Remote = TabBridge.Register(id, title);   // the standalone TabletExt shows it
            else Injector.AddToLiveTablet(app);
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

        /// <summary>
        /// This app's twin in the standalone TabletExt when <see cref="TabBridge"/> forwards (null: the plugin shows it itself).
        /// [Forwarded] methods keep the local state and replay the call there instead of touching the tablet.
        /// </summary>
        internal object? Remote;

        private bool Forward(MethodBase method, params object?[] args)
        {
            if (Remote == null) return false;
            TabBridge.Call(Remote, method, args);
            return true;
        }

        private RectTransform? _content;

        /// <summary>The window's content area while the app is open, otherwise null.</summary>
        public RectTransform? Content
        {
            get => Remote != null ? TabBridge.Content(Remote) : _content;
            internal set => _content = value;
        }
        public bool IsOpen => Content != null;

        internal GameObject? LiveWindow;

        // ------------------------------------------------------------ button

        /// <summary>Window title and default tooltip text.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp SetTitle(string title) { _title = title; _titleFn = null; if (!Forward(MethodBase.GetCurrentMethod()!, title)) Injector.Refresh(this); return this; }

        /// <summary>
        /// Translated window title: called again whenever the tablet is set up or any app opens, so it follows the
        /// game's language. E.g. <c>.SetTitle(() =&gt; Loc.T("Bank"))</c>.
        /// </summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp SetTitle(Func<string> title) { _titleFn = title; if (!Forward(MethodBase.GetCurrentMethod()!, title)) Injector.Refresh(this); return this; }

        /// <summary>Second line of the app button's tooltip.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp Tooltip(string description) { _tooltip = description ?? ""; _tooltipFn = null; if (!Forward(MethodBase.GetCurrentMethod()!, description)) Injector.Refresh(this); return this; }

        /// <summary>Translated tooltip, re-read like <see cref="SetTitle(Func{string})"/>.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp Tooltip(Func<string> description) { _tooltipFn = description; if (!Forward(MethodBase.GetCurrentMethod()!, description)) Injector.Refresh(this); return this; }

        /// <summary>Upper icon layer of the app button (the lower layer, the button itself, stays the game's).</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp Icon(Sprite? sprite) { IconSprite = sprite; if (!Forward(MethodBase.GetCurrentMethod()!, sprite)) Injector.Refresh(this); return this; }

        /// <summary>Upper icon layer from a PNG/JPG file. Relative paths are resolved against BepInEx/plugins.</summary>
        public TabletApp Icon(string imagePath) => Icon(LoadSprite(imagePath));

        /// <summary>Upper icon layer from a game sprite, by asset name (first match among the given names).</summary>
        public TabletApp IconFromGame(params string[] spriteNames) => Icon(TabletUi.FindSprite(spriteNames));

        /// <summary>Tint of the upper icon layer.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp IconTint(Color color) { IconTintColor = color; if (!Forward(MethodBase.GetCurrentMethod()!, color)) Injector.Refresh(this); return this; }

        /// <summary>Position in the bar among TabletExt apps (lower = higher up). Default 0, then registration order.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp Order(int order) { SortOrder = order; Forward(MethodBase.GetCurrentMethod()!, order); return this; }

        /// <summary>
        /// Show or hide the app button (e.g. from a mod's on/off setting). Applies live; hiding also closes the app
        /// if it is open. Hidden apps stay registered, so showing them again needs no new Register call.
        /// </summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)]
        public TabletApp Visible(bool visible)
        {
            IsVisible = visible;
            if (Forward(MethodBase.GetCurrentMethod()!, visible)) return this;
            if (!visible) Injector.Close(this);
            Injector.ApplyVisible(this);
            return this;
        }

        // ------------------------------------------------------------ window

        /// <summary>Show or hide the window's background panel (the tablet frame stays).</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp Background(bool show) { ShowBackground = show; if (!Forward(MethodBase.GetCurrentMethod()!, show)) Injector.ApplyBackground(this); return this; }

        /// <summary>Tint the background panel.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp BackgroundColor(Color color) { BackgroundTint = color; ShowBackground = true; if (!Forward(MethodBase.GetCurrentMethod()!, color)) Injector.ApplyBackground(this); return this; }

        /// <summary>Wrap the content in a mouse-wheel scroll view (content grows with its children).</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp Scrollable(bool scroll = true) { ScrollContent = scroll; Forward(MethodBase.GetCurrentMethod()!, scroll); return this; }

        /// <summary>Inner padding of the content area, in pixels.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp Padding(float left, float top, float right, float bottom) { Pad = new Vector4(left, top, right, bottom); Forward(MethodBase.GetCurrentMethod()!, left, top, right, bottom); return this; }

        // ------------------------------------------------------------ lifecycle

        /// <summary>Build your UI into the content rect. Runs each time the window is created (the game rebuilds windows on open).</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp OnBuild(Action<RectTransform> build) { Build = build; Forward(MethodBase.GetCurrentMethod()!, build); return this; }

        /// <summary>Runs every time the window becomes visible (after OnBuild).</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp OnShow(Action shown) { Shown = shown; Forward(MethodBase.GetCurrentMethod()!, shown); return this; }

        /// <summary>Runs every frame while the window is open.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp OnUpdate(Action tick) { Tick = tick; Forward(MethodBase.GetCurrentMethod()!, tick); return this; }

        /// <summary>Runs when the window closes.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public TabletApp OnClose(Action closed) { Closed = closed; Forward(MethodBase.GetCurrentMethod()!, closed); return this; }

        /// <summary>Opens the app (as if its button was clicked). Needs an in-game tablet.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public void Open() { if (!Forward(MethodBase.GetCurrentMethod()!)) Injector.Open(this); }

        /// <summary>Closes the app if it is open.</summary>
        [Forwarded, MethodImpl(MethodImplOptions.NoInlining)] public void Close() { if (!Forward(MethodBase.GetCurrentMethod()!)) Injector.Close(this); }

        // ------------------------------------------------------------ helpers

        private static Sprite? LoadSprite(string path)
        {
            try
            {
                if (!Path.IsPathRooted(path)) path = Path.Combine(BepInEx.Paths.PluginPath, path);
                if (!File.Exists(path)) { Module.Log.LogWarning($"Icon file not found: {path}"); return null; }
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path))) { Module.Log.LogWarning($"Icon file is not a PNG/JPG: {path}"); return null; }
                tex.filterMode = FilterMode.Bilinear;
                tex.hideFlags = HideFlags.HideAndDontSave;
                var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                s.hideFlags = HideFlags.HideAndDontSave;
                s.name = Path.GetFileNameWithoutExtension(path);
                return s;
            }
            catch (Exception ex) { Module.Log.LogError($"Loading icon '{path}' failed: {ex.Message}"); return null; }
        }
    }
}
