# Diadem Express

A Dalamud API 15 plugin that travels to the modern gathering Diadem on demand. Built for personal convenience; it does not gather, farm, keep a duty going, or automatically repeat entry.

## Install

1. Enable vnavmesh. Its maintainer's project is https://github.com/awgil/ffxiv_navmesh. Automatic movement requires it; otherwise the plugin prompts you to walk into interaction range.
2. Open `/xlsettings` in FFXIV, Experimental → Custom Plugin Repositories.
3. Add `https://raw.githubusercontent.com/mjtaylor31666/DiademExpress/main/pluginmaster.json` and save.
4. Open `/xlplugins`, search for **Diadem Express**, and install.
5. Type `/diademexpress` and press **ENTER DIADEM**.

## What it does

- Check login state, home world, solo party status, level 10+ gathering job, and completion of Towards the Firmament. The modern Diadem must already be unlocked.
- Optionally equip a saved Botanist, Miner or Fisher gearset, if you enter its number in settings. 0 means use the current job.
- Find Foundation on your unlocked aetheryte list, check the teleport gil limit (default 2,000), and request the teleport. Aetheryte tickets are accepted if the checkbox is enabled.
- Use Foundation's main aetheryte if nearby; otherwise walk to the Gatekeep Thomelin.
- Select the Firmament travel option, then walk to Aurvael in the Firmament.
- Select a recognized Diadem entry option, accept the matching entry prompt, and click Commence only for a verified Diadem duty title.
- Stop on successful zone entry; no movement inside the Diadem.
- Cancel using the cancel button or `/diademexpress stop`. A teleport or queue already issued to the game cannot be automatically undone.
- `/diademexpress now` or `/diademexpress enter` starts the trip without opening the window.

## Requirements and limitations

Requires the English game client for dialogue matching. You need to finish **Towards the Firmament** and the Diadem introductory NPC unlock steps, have Foundation attuned for teleporting, be on your home world and be a level 10+ gatherer. This version is designed for solo entry. Dismount, leave combat/duty, finish crafting or gathering, and close other dialogues before pressing the button.

The plugin stops on unexpected prompts, unrecognized dialogue, navigation failure, timeouts or competing activities. If a UI button cannot be activated automatically, you may need to click it in game. A custom gearset will only be equipped if it belongs to a valid level 10+ gathering job.

NPC and zone IDs were checked against game sheets. Game client callbacks and pathfinding are patch-sensitive. The plugin has been compiled against the distributed API 15 Dalamud SDK; it has **not** been tested in a live FFXIV session. Validate it with your character before relying on unattended entry. Third-party plugins may violate the FFXIV terms of service; use at your own risk.

## Build and test

.NET 10 SDK and Dalamud API 15 DLLs in `DALAMUD_HOME`.

```sh
dotnet build DiademExpress/DiademExpress.csproj -c Release
dotnet run --project Tests/Tests.csproj -c Release
```

The tests check destination and dialogue filters, not in-game interaction. Package the DLL, manifest, deps.json and PDB at the root of latest.zip. No game-provided DLLs or assets are redistributed.
