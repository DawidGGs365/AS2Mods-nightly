using System;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.UI;

namespace UnofficialUpdate.TabletExt
{
    /// <summary>
    /// Sits on each app's window template. The tablet instantiates the template on every open; the copy's OnEnable
    /// builds the content (managed state and runtime listeners don't survive Instantiate, the GameObject name does,
    /// so the app is looked up by name).
    /// </summary>
    public class AppWindow : MonoBehaviour
    {
        public AppWindow(IntPtr ptr) : base(ptr) { }

        private bool _built;
        private TabletApp? _app;
        private RectTransform? _content;

        private void OnEnable()
        {
            if (!_built)
            {
                _built = true;
                _app = TabletApps.Find(Injector.IdFromName(gameObject.name));
                if (_app == null) return;
                try
                {
                    Injector.ApplyBackground(_app, gameObject);
                    _content = CreateContent(_app);
                    _app.Build?.Invoke(_content);
                }
                catch (Exception ex) { Module.Log.LogError($"App '{_app.Id}' OnBuild failed: {ex}"); }
            }
            if (_app == null || _content == null) return;
            _app.Content = _content;
            _app.LiveWindow = gameObject;
            Safe(_app.Shown, "OnShow");
        }

        private void Update()
        {
            if (_app?.Tick != null && _app.LiveWindow == gameObject) Safe(_app.Tick, "OnUpdate");
        }

        private void OnDisable()
        {
            if (_app == null || _app.LiveWindow != gameObject) return;
            _app.Content = null;
            _app.LiveWindow = null;
            Safe(_app.Closed, "OnClose");
        }

        [HideFromIl2Cpp]
        private void Safe(Action? a, string what)
        {
            if (a == null) return;
            try { a(); }
            catch (Exception ex) { Module.Log.LogError($"App '{_app?.Id}' {what} failed: {ex}"); }
        }

        [HideFromIl2Cpp]
        private RectTransform CreateContent(TabletApp app)
        {
            var host = TabletUi.FindDeep(transform, "Background") ?? transform;
            var area = TabletUi.NewRect("TabletExt Content", host);
            TabletUi.Stretch(area, app.Pad.x, app.Pad.w, app.Pad.z, app.Pad.y);
            if (!app.ScrollContent) return area;

            // viewport (mask + wheel) and a top-anchored column that grows with its children
            var img = area.gameObject.AddComponent<Image>();
            img.color = new Color(0, 0, 0, 0);
            area.gameObject.AddComponent<RectMask2D>();
            var inner = TabletUi.NewRect("Scroll Content", area);
            inner.anchorMin = new Vector2(0, 1);
            inner.anchorMax = new Vector2(1, 1);
            inner.pivot = new Vector2(0.5f, 1);
            inner.offsetMin = inner.offsetMax = Vector2.zero;
            TabletUi.AddColumn(inner.gameObject, 6);
            var fit = inner.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = area.gameObject.AddComponent<ScrollRect>();
            sr.content = inner;
            sr.viewport = area;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30f;
            sr.inertia = false;
            return inner;
        }
    }
}
