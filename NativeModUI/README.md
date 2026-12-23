# NativeModUI

A small framework for **Animal Shelter 2** that adds a native-looking **Mods** tab to the game's own Settings menu. Any mod can put its options there with a few lines of code.

No custom windows, no IMGUI: rows are built from the game's own setting templates, so they look and behave like the built-in settings, including the **Apply** / **Reset to defaults** buttons.

- **Version**: 1.2.0
- **Plugin ID**: `com.dawidggs.nativemodui`
- **Loader**: BepInEx 6.0.0-be.782 (IL2CPP)
- **Used by**: Autosave Tools, Realistic Bank, Speed Mod, Worker Extensions

---

## For players

### Requirements

1. The game itself
1. [BepInEx 6.0.0-be.782](https://builds.bepinex.dev/projects/bepinex_be) (Bleeding Edge, IL2CPP x64). This exact version is confirmed working.

### Installation

1. Extract BepInEx into the main game folder.
1. Put `NativeModUI.dll` in `<game folder>/BepInEx/plugins`, together with any mod that uses it. Don't install the `NativeModUI.Example.dll` demo.
1. Launch the game. The **Mods** tab only appears when at least one installed mod registers settings.

### How the Mods tab works

- Edits are a draft until you press **Apply** (greyed out while nothing changed).
- **Reset to defaults** fills in each mod's default values; press **Apply** to keep them.
- Switching tabs or closing the menu discards unapplied edits, just like the game's own tabs.
- Buttons in the list (for example "Save game now") act immediately.

---

## For modders

### 1. Reference the framework

Add a reference to `NativeModUI.dll` (don't ship it inside your mod; it's its own plugin):

```
<Reference Include="NativeModUI">
  <HintPath>path\to\NativeModUI.dll</HintPath>
  <Private>false</Private>
</Reference>
```

Or, next to this repository, reference the project (see `Example/ExampleMod.csproj`, which also imports `GameRefs.props`):

```
<ProjectReference Include="..\NativeModUI\NativeModUI.csproj" Private="false"
                  SetConfiguration="Configuration=$(Configuration)"
                  GlobalPropertiesToRemove="DeployToGame" />
```

`SetConfiguration` builds the framework in the same configuration as your mod (otherwise it defaults to Debug), and `GlobalPropertiesToRemove` makes `-p:DeployToGame=true` copy only your mod, not the framework.

### 2. Depend on it and register in `Load()`

```
using NativeModUI;

public static class MyPluginInfo
{
    public const string PLUGIN_GUID    = "com.dawidggs.mymod";
    public const string PLUGIN_NAME    = "My Mod";
    public const string PLUGIN_VERSION = "1.0.0";
}

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
[BepInDependency(NativeModUI.Plugin.Guid)]
public class MyPlugin : BasePlugin
{
    public override void Load()
    {
        var enabled = Config.Bind("General", "Enabled", true, "Master switch.");
        var speed   = Config.Bind("General", "Speed", 1.5f, "Speed multiplier.");
        var mode    = Config.Bind("General", "Mode", MyEnum.Normal, "Mode.");

        ModSettings.Register(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME)
            .Toggle("Enabled", enabled)
            .Slider("Speed", speed, 0.5f, 5f, step: 0.5f, format: "0.0x")
            .Dropdown("Mode", mode);
    }
}
```

Register in `Load()`, so the section exists before the first settings menu is created. The main menu and the in-game pause menu each build their own settings menu, and both get the tab.

### API

All methods return the same `ModPage`, so they can be chained. Each one also has an overload that takes `get` / `set` / `default` delegates instead of a `ConfigEntry`, for values that aren't stored in a BepInEx config.

- **`Toggle(label, ConfigEntry<bool>)`** - Row: on/off (the game's paw toggle)
- **`Slider(label, ConfigEntry<float>, min, max, step = 0, format = "0.##")`** - Row: slider plus value box (typing works too)
- **`Slider(label, ConfigEntry<int>, min, max, step = 1)`** - Row: whole-number slider
- **`Dropdown(label, ConfigEntry<TEnum>)`** - Row: options are the enum names
- **`Dropdown(label, ConfigEntry<int>, options)` / `(label, ConfigEntry<string>, options)`** - Row: stores the index or the text
- **`Text(label, ConfigEntry<string>, validate = null, maxLength = 64)`** - Row: text box; `validate` returns an error message or `null`
- **`Button(label, buttonText, Func<string?> onClick)`** - Row: immediate action; the returned text is shown next to the label
- **`Header(text)`** - Row: sub-header inside your section (your mod title header is automatic)
- **`EnabledWhen(toggleEntry, value = true)`** - Modifier: greys out the row added just before it unless that toggle is `value` (follows unapplied edits live)
- **`Label(() => text)`** - Modifier: live label for the row added just before it, re-read every time the Mods tab is shown (e.g. to show a value from the loaded game)

`ModSettings.Unregister(id)` removes a section; open menus rebuild their rows the next time the tab is shown.

### Notes

- Labels are plain strings: the framework doesn't do localization.
- Values are written only on **Apply**. `ConfigEntry.SettingChanged` fires then, so react to it if needed.
- Exceptions in your getters, setters or buttons are caught and logged, so a broken row can't break the menu.
- The framework doesn't modify game files and doesn't touch the game's own settings data. See `CLAUDE.md` for how it works.

## Building

```
dotnet build -c Release                         # framework
dotnet build Example -c Release                 # example mod
dotnet build -c Release -p:DeployToGame=true    # also copy the dll into <GameDir>/BepInEx/plugins
dotnet build -p:GameDir="D:\Steam\steamapps\common\Animal Shelter 2"
```

You need the .NET 6 SDK, and the game must have been started once with BepInEx 6 IL2CPP so that `BepInEx/interop` exists. `GameRefs.props` holds the default `GameDir` and every game reference.

---

## Changelog

### 1.2.0

- **New:** `Label(() => text)` gives the previous row a live label, refreshed every time the Mods tab is shown.

### 1.1.0

- **New:** `EnabledWhen(toggleEntry, value)` greys out the previous row unless a toggle has the given value. It follows the toggle's unapplied edit live.
- **Fixed:** Apply and "Reset to defaults" on the Mods page were swapped: the button labelled Apply reset the page to defaults, and the one labelled Reset applied. The game's settings menu stores its two bottom buttons the wrong way round (unnoticed in vanilla, which only shows and hides them together). NativeModUI now takes them from the settings page itself.

### 1.0.0

- First release.
- Adds one **Mods** tab to the game's Settings menu (main menu and pause menu), built from the game's own setting rows, so it looks native.
- Row types: header, toggle, slider (number box included), dropdown, text field with validation, and button.
- **Apply** / **Reset to defaults** work like the game's own tabs: edits are a draft until Apply, and switching tabs or closing discards them.
- The tab only appears when at least one installed mod registers settings.
