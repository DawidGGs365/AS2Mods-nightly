using BepInEx;
using BepInEx.Unity.IL2CPP;
using TabletExt;
using TMPro;
using UnityEngine;

namespace TabletExtExample
{
    /// <summary>Minimal TabletExt app: icon, tooltip, scrollable content, a live counter and a background switch.</summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(TabletExt.Plugin.Guid)]
    public class ExamplePlugin : BasePlugin
    {
        private int _clicks;
        private TMP_Text? _counter;
        private bool _tinted;

        public override void Load()
        {
            var app = TabletApps.Register(MyPluginInfo.PLUGIN_GUID, "Example App")
                .Tooltip("TabletExt demo app.")
                .IconFromGame("UI_Coin", "UI_Cash_1")      // or .Icon("MyMod/icon.png") from BepInEx/plugins
                .Scrollable();

            app.OnBuild(content =>
            {
                TabletUi.Header(content, "Hello from TabletExt");
                TabletUi.Text(content, "This window is a TabletExt app. Everything here is built in OnBuild.", lines: 2);
                _counter = TabletUi.Text(content, "Clicks: 0", 1.2f, bold: true);
                TabletUi.Button(content, "Click me", () => { _clicks++; if (_counter != null) _counter.text = $"Clicks: {_clicks}"; });
                TabletUi.Button(content, "Toggle background tint", () =>
                {
                    _tinted = !_tinted;
                    app.BackgroundColor(_tinted ? new Color(0.85f, 0.95f, 0.8f) : Color.white);
                });
                TabletUi.Button(content, "Close app", app.Close);
                for (int i = 1; i <= 15; i++) TabletUi.Text(content, $"Scroll line {i}");
            });
            app.OnShow(() => { if (_counter != null) _counter.text = $"Clicks: {_clicks}"; });
        }
    }
}
