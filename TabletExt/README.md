# TabletExt

A small framework for **Animal Shelter 2** that lets mods add their own **apps to the in-game tablet**: an icon at the bottom of the app bar and a window that opens like the game's own apps.

- **Version**: 1.2.0
- **Plugin ID**: `com.dawidggs.tabletext`
- **Loader**: BepInEx 6.0.0-be.782 (IL2CPP)
- **Requires**: nothing else
- **Multiplayer**: ❌ single player only

---

## For players

Install it when a mod asks for it. On its own it only does one thing: the tablet's **app bar scrolls with the mouse wheel**, so any number of extra apps fits. You can turn that off in `BepInEx/config/com.dawidggs.tabletext.cfg` (`ScrollableAppBar`).

### Requirements

1. The game itself
1. [BepInEx 6.0.0-be.782](https://builds.bepinex.dev/projects/bepinex_be) (Bleeding Edge, IL2CPP x64). This exact version is confirmed working.

### Installation

1. Extract BepInEx into the main game folder.
1. Put `TabletExt.dll` in `<game folder>/BepInEx/plugins`. Don't install the `TabletExt.Example.dll` demo.
1. Launch the game.

---

## For modders

Reference `TabletExt.dll` (Private=false, don't ship it inside your mod), add `[BepInDependency(TabletExt.Plugin.Guid)]` and register in `Load()`. Use your plugin GUID as the app id:

```
var app = TabletApps.Register(MyPluginInfo.PLUGIN_GUID, "My App")
    .Tooltip("What my app does.")
    .Icon("MyMod/icon.png")          // upper icon layer, file in BepInEx/plugins
    .Scrollable();

app.OnBuild(content =>
{
    TabletUi.Header(content, "Hello");
    TabletUi.Text(content, "Built with TabletExt.");
    TabletUi.Button(content, "Close", app.Close);
});
```

### App button

- `SetTitle(text)` - window title and tooltip title
- `Tooltip(text)` - tooltip description
- `Icon(Sprite)` / `Icon("path.png")` / `IconFromGame("UI_Coin", ...)` - sets the **upper** icon layer; the lower layer (the button itself) stays the game's
- `IconTint(Color)` - tints the upper layer
- `Order(int)` - position among TabletExt apps
- `Visible(bool)` - show or hide the app button live (hiding also closes the app), e.g. for a mod's on/off setting

### Window

- `Background(bool)` - show or hide the window's background panel
- `BackgroundColor(Color)` - tint the background panel
- `Scrollable()` - content becomes a mouse-wheel scroll view that stacks children vertically
- `Padding(left, top, right, bottom)` - inner padding (default 60, 40, 60, 40)

Icon, tooltip and background changes apply live, even while the window is open.

### Lifecycle

- `OnBuild(Action<RectTransform>)` - build your UI; runs every time the window is created (the game rebuilds windows on each open)
- `OnShow(Action)`, `OnUpdate(Action)` (every frame while open), `OnClose(Action)`
- `Open()`, `Close()`, `IsOpen`, `Content`

### TabletUi helpers (optional)
Native-looking pieces cloned from the game's Settings menu: `Column`, `Row`, `Space`, `Text`, `Header`, `Button`, `Picture`, `Slider` (the game's settings slider with number box), plus `FindSprite`, `Hex`, `Stretch`, `Height`. Plain uGUI works too.

### Notes

- Exceptions in your callbacks are caught and logged, so a broken app can't break the tablet.
- Labels are plain strings: the framework doesn't do localization.
- Compatible with Realistic Bank (the app bar is made scrollable only once).
- See `Example/ExamplePlugin.cs` for a complete app.

### Building
Needs the .NET 6 SDK and the **NativeModUI** source folder next to this one (it provides `GameRefs.props`).

```
dotnet build -c Release                         # framework
dotnet build Example -c Release                 # example app
dotnet build -c Release -p:DeployToGame=true    # also copy the dll into BepInEx/plugins
```

---

## Changelog

### 1.2.0

- **Fixed:** a green bar stayed on the left of the screen in photo mode (the scrolling app bar's background wasn't hidden with the bar).
- **New for app makers:** `Visible(bool)` shows or hides an app button live, so a mod can turn its app off from its settings.
- Optimized mods code for better performance.

### 1.1.0

- **New for app makers:** translated app titles and tooltips (`SetTitle(() => ...)`, `Tooltip(() => ...)`); they follow the game's language.
- Optimized mods code for better performance.

### 1.0.1

- **Fixed:** `TabletUi.Button` buttons could come out greyed out and unclickable (copied from the game's Apply button while it was disabled).

### 1.0.0

- First release: register tablet apps with an icon, tooltip, window background and content built in code.
- The tablet app bar is scrollable by default.
