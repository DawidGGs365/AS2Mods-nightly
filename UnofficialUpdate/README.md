# Unofficial Update

One BepInEx 6 (IL2CPP) plugin for Animal Shelter 2, `com.dawidggs.unofficialupd`. Everything it contains is built from this folder.

## Layout

```
UnofficialUpdate.csproj         the only project
src/
  Plugin.cs                     start-up: frameworks, then every module, then Harmony (class by class)
  MyPluginInfo.cs, VersionTag.cs
  Shared/                       helpers for all modules
    Loc.cs, Translations.cs     one translation table for the whole plugin (merged from each module's Strings.cs)
    I2Terms.cs                  adds our texts as I2 terms
  Frameworks/
    NativeModUI/                "Mods" tab in the game's Settings (ModSettings, NatUiBridge)
    TabletExt/                  tablet apps (TabletApps) and scrollable app bar
  Modules/
    WorkerExt/ RealisticBank/ PetDispensers/ SpeedMod/ RealtimeScale/ BugFixes/ NoDisconnectWindow/
    TagCountdownFix/ AutosaveTools/ RadioMemory/ PetClothing/ SleepAnytime/
assets/PetDispensers/           embedded into UnofficialUpdate.dll
docs/modules/                   per-module descriptions written when each was a standalone mod (IDs/install steps there are outdated)
```

Each module is namespace `UnofficialUpdate.<Folder>` with a static `Module` class: its log, its settings and
`Init(...)`, which `Plugin.Load` calls. Patch-only modules (PetDispensers, NoDisconnectWindow) have no `Init`: Harmony applies
their patches with the rest of the assembly.

## Adding a module

1. `src/Modules/MyThing/Module.cs` with `namespace UnofficialUpdate.MyThing` and
   `internal static class Module { internal static ManualLogSource Log => Plugin.SharedLog; internal static void Init(BasePlugin host, ModPage page, string section) { ... } }`
2. Put its `[HarmonyPatch]` classes next to it. Nothing to register: every patch class in the assembly is applied.
3. Add `Start("MyThing", () => MyThing.Module.Init(this, page, "MyThing"));` to `Plugin.Load`.
4. Translated texts: add `Strings.cs` (`Build()` table) and list it in `src/Shared/Loc.cs`; use `Loc.T("English")`.

## Build

```
dotnet build -c Release -p:GameDir="/path/to/Animal Shelter 2"            # GameDir needs BepInEx/interop
dotnet build -c Release -p:DeployToGame=true                             # also copies the dll to BepInEx/plugins
```

## Framework compatibility

- Standalone `NativeModUI.dll` / `TabletExt.dll` (other mods may need them) can be installed next to the plugin. They load
  first, and the plugin hands them its settings pages (`NatUiBridge`) and tablet apps (`TabBridge`): one Mods tab, one tablet
  framework. Both bridges check the standalone's whole API first; if it's too old, the plugin shows its own tab / apps and logs a warning.
