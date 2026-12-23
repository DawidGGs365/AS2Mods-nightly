# Free Camera

Fly the camera anywhere in **Animal Shelter 2**. Great for screenshots, checking on pets from above or just looking around your shelter.

- **Version**: 1.0.0
- **Plugin ID**: `com.dawidggs.freecam`
- **Loader**: BepInEx 6.0.0-be.782 (IL2CPP)
- **Requires**: NativeModUI 1.1.0+
- **Multiplayer**: ❌ single player only

---

## Features

- 🎥 Press **F7** to detach the camera, press it again to snap back to your character.
- 🧍 Your character stands still while you fly; pets, workers and visitors carry on as normal.
- ⏸️ Works while the game is paused, so you can freeze a moment and frame it.
- 🎛️ Fly speed and mouse sensitivity in the game's settings.

## Controls

- **F7** - free camera on / off
- **Mouse** - look around
- **W A S D** - fly
- **E / Space** - up, **Q / Ctrl** - down
- **Shift** - 4× faster, **Alt** - 4× slower
- **Mouse wheel** - change speed while flying

While flying, the game's own keys are paused (so Shift doesn't sprint, Space doesn't jump). Land with **F7** before opening menus.

## Settings

In game: **Settings → Mods → Free Camera**. File: `BepInEx/config/com.dawidggs.freecam.cfg`.

- **Fly speed** - Default: 4.0 m/s, Range: 0.5 – 20 m/s
- **Mouse sensitivity** - Default: 1.00×, Range: 0.1× – 3×
- **ToggleKey** (config file only) - Default: F7

## Requirements

1. The game itself
1. [BepInEx 6.0.0-be.782](https://builds.bepinex.dev/projects/bepinex_be) (Bleeding Edge, IL2CPP x64). This exact version is confirmed working.
1. **NativeModUI** 1.1.0+ (separate download), which provides the settings page

## Installation

1. Extract BepInEx into the main game folder.
1. Put `NativeModUI.dll` and `FreeCam.dll` in `<game folder>/BepInEx/plugins`.
1. Launch the game.

## Building from source

Needs the .NET 6 SDK and the **NativeModUI** source folder next to this one (it provides `GameRefs.props`):

```
AS2/
├── NativeModUI/
└── FreeCam/
```

```
dotnet build -c Release
```

---

## Changelog

### 1.0.0

- First release: free-flying camera with speed and sensitivity settings.
