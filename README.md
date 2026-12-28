# Animal Shelter 2 Mods

A collection of mods, frameworks and developer tools for **Animal Shelter 2**, built on BepInEx 6 (IL2CPP).

This is an unofficial community project and is not affiliated with, endorsed by or supported by the game's developer or publisher.

The repository contains all my Animal Shelter 2 mods, along with the frameworks and tools I've developed to make modding easier. It also includes some decompilation and game inspection tools that help dig through the game's code.

## Mods

| Mod | What it does |
| --- | --- |
| Unofficial Update | Fixes and features bundled into one plugin. |
| NativeModUI | Adds a native-looking Mods tab to the game's Settings. |
| TabletExt | Allows mods to add their own apps to the in-game tablet. |
| Extra Breeds | Adds new dog breeds, starting with the Australian Shepherd. |
| Free Camera | Lets you fly the camera around freely (F7). Requires NativeModUI. |
| Encyclopedia Unlocker | Unlocks encyclopedia entries. |
| NoDisconnectWindow | Removes the false "connection lost" popup in single-player. |
| Code Miner | Developer tool for inspecting and dumping game code in-game (F9). |

Nightly builds are built automatically. They're experimental and haven't necessarily been tested, so expect occasional bugs.

Stable releases are available on [Nexus Mods](https://www.nexusmods.com/games/animalshelter2/mods).

## Repository Structure

This is a monorepo, but each mod is kept in its own separate folder and is built independently.

## Installation

1. Install [BepInEx 6 bleeding edge (build 782)](https://builds.bepinex.dev/projects/bepinex_be/782/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.782%2Bac4f64a.zip).
2. Launch the game once to let BepInEx initialize, then close it.
3. Extract the mod into `Animal Shelter 2/BepInEx/plugins/`.

## Building

You need the **.NET 6 SDK**. Newer SDK versions may also work, but .NET 6 is the version I've tested against.

To build a mod, run:

```bash
dotnet build <ModFolder>/<Mod>.csproj -c Release
```

To automatically deploy the build into your game, configure `GameDir` in the mod's `.csproj` file or pass it directly. For example:

```bash
dotnet build FreeCam/FreeCam.csproj -c Release -p:DeployToGame=true -p:GameDir="/home/user/.steam/steam/steamapps/common/Animal Shelter 2"
```

## Licenses

- All mods are licensed under MIT (see `LICENSE`).
- **Code Miner** includes [Iced](https://github.com/icedland/iced), which is also MIT licensed.

## AI notice

**All mods included in this repo were written with heavy AI assistance. That doesn't change the fact that I run basic tests before pushing and they mostly work. If you don't like it then just don't use my mods.**

## Like the mods? Be part of the development.

My mods are and always will be free and open source, but your support can help make them even better!

[![Buy Me a Coffee](https://img.buymeacoffee.com/button-api/?text=Buy%20me%20a%20coffee&emoji=&slug=DawidGGs&button_colour=FFDD00&font_colour=000000&font_family=Cookie&outline_colour=000000&coffee_colour=ffffff)](https://buymeacoffee.com/DawidGGs)
