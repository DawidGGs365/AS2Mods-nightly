# Extra Breeds

New dog breeds for **Animal Shelter 2**, built from the game's own models, animations and coats so they look and behave like vanilla pets. First breed: the **Australian Shepherd**.

- **Version**: 1.0.0
- **Plugin ID**: `com.dawidggs.extrabreeds`
- **Loader**: BepInEx 6.0.0-be.782 (IL2CPP)
- **Requires**: nothing else
- **Multiplayer**: ❌ single player only

---

## Features

- 🐕 **Australian Shepherd**, as an adult and as a puppy that grows up into one.
- 🎨 Real Aussie coats only: **blue merle**, **blue merle tricolour** and **black tricolour**.
- 🏠 Arrives at your shelter like any other dog, just as often as every other breed.
- 📖 Own name and encyclopedia description in all 13 game languages.
- 🧩 Treated like a Border Collie wherever the game cares about the breed: cage sizes, favourite food, diseases, washing tools and tasks.
- 📦 No new files: everything is reused from the game, so the download is tiny.

## Requirements

1. The game itself
1. [BepInEx 6.0.0-be.782](https://builds.bepinex.dev/projects/bepinex_be) (Bleeding Edge, IL2CPP x64). This exact version is confirmed working.

## Installation

1. Extract BepInEx into the main game folder.
1. Put `ExtraBreeds.dll` in `<game folder>/BepInEx/plugins`.
1. Launch the game.

## Uninstalling

⚠️ Saves remember which pets are Australian Shepherds. Adopt or release all of them (and save) **before** removing the mod, or keep the mod installed for those saves.

## Building from source

Needs the .NET 6 SDK and the **NativeModUI** source folder next to this one (it provides `GameRefs.props`):

```
AS2/
├── NativeModUI/
└── ExtraBreeds/
```

```
dotnet build -c Release
```

---

## Changelog

### 1.0.0

- First release: Australian Shepherd (adult and puppy) with three coats, translated into all 13 game languages.
