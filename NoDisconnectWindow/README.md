# No Disconnect Window

Removes the false fullscreen **"connection lost"** popup that can appear in single player games of **Animal Shelter 2** when BepInEx is installed, and blocks you from playing.

- **Version**: 1.1.0
- **Plugin ID**: `com.dawidggs.nodisconnectwindow`
- **Loader**: BepInEx 6.0.0-be.782 (IL2CPP)
- **Requires**: nothing else
- **Multiplayer**: ❌ not supported (see below)

> **Note:** multiplayer still does **not** work while **any** mods are installed. This mod doesn't change that.

---

## Why the popup appears

Found in the game's network code:

1. The game shows the popup whenever its local network client stops, **unless** the stop was marked as "properly closed".
1. The code that sets that mark is **never called anywhere**, so every stop counts as a lost connection.
1. Single player runs as a local server with your own client connected to it, and that client is stopped and restarted during scene changes.
1. In the vanilla game the popup usually disappears with the scene change. With BepInEx loaded it can stay on screen, even though the game underneath works fine.

The game has **no mod detection code**. The popup is not a mod check, just this bug.

## What the mod does

- Hides the popup **only when it's false**:

   - your game is the **host** (a host can't lose its connection to itself), or
   - the game is **quitting**.

- If you join someone else's game as a client and really lose the connection, the game's popup still shows as normal.
- Each hidden popup is written to `BepInEx/LogOutput.log` together with the network state at that moment.

## Requirements

1. The game itself
1. [BepInEx 6.0.0-be.782](https://builds.bepinex.dev/projects/bepinex_be) (Bleeding Edge, IL2CPP x64). This exact version is confirmed working; others may work but aren't guaranteed.

## Installation

1. Extract BepInEx into the main game folder.
1. Put `NoDisconnectWindow.dll` in `<game folder>/BepInEx/plugins`.
1. Launch the game.

## Changelog

### 1.1.0

- **Changed:** reworked from the game's actual network code. Instead of blocking the popup completely, it now hides it only when it's false (you are the host, or the game is quitting).
- **Fixed:** real disconnects from another player's host show the game's popup again.
- **New:** each hidden popup is logged with the network state, to help pin down the exact trigger.

### 1.0.0

- First release: hides the "connection lost" popup.
