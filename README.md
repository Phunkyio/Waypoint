# Waypoint

A client-side Lethal Company mod that draws a walking path on the floor to where you want to go: the ship, the main entrance, the closest exit, loot, or a teammate.

Only you need it installed. Waypoint adds no network objects and sends nothing to other players, so it works in any lobby.

## Features

- **A hold-to-open wheel.** Hold the wheel key (Y by default), point with the mouse, and let go to pick a destination. Each choice shows its walking distance. The wheel is a see-through ring of slices with icons, and a card in the middle spells out whatever you're pointing at: its full name, distance, and what letting go will do.
- **Destinations:**
  - **Ship**
  - **Main entrance**
  - **Closest exit** (inside the facility), or **closest entrance** (outside), by walking distance
  - **Loot.** Point at it and push outward for **Nearer / Closest / Further**. Only scrap inside the facility counts, and items someone is holding or that are already on the ship are skipped.
  - **Teammate.** Pushing outward opens a ring of names with their distances. Dead teammates are shown in red, and big lobbies get a third ring.
- **Several lines at once, each in its own colour.** For example, keep the closest-exit line on while you follow the loot line. Picking a destination again turns its line off, and letting go in the wheel's centre ("All off") turns every line off.
- **Loot moves on.** When the item a loot line points at is picked up, the line moves to the next closest item.
- **Routes through doors.** If your destination is on the other side of the facility walls, Waypoint picks the door with the shortest total walk.
- **Edge arrows.** When a line heads behind you or out of view, an arrow at the left or right edge of the screen shows which way to turn.
- **On-screen readout** of every active line and its distance.
- **Handles weak NavMesh.** On modded moons the path can have gaps. Waypoint bridges a gap with a faint straight line and marks the distance as approximate (`~42 m`).

## Settings

Settings live in `BepInEx/config/Phunkyio.Waypoint.cfg`. They also appear in [LethalConfig](https://thunderstore.io/c/lethal-company/p/AinaVT/LethalConfig/) and [LethalSettings](https://thunderstore.io/c/lethal-company/p/willis81808/LethalSettings/) when either is installed; both are optional. LethalConfig shows every setting. LethalSettings shows all of them except `WheelKey`, which it lists but can't change.

| Section | Setting | Default | What it does |
|---|---|---|---|
| Controls | `WheelKey` | `<Keyboard>/y` | Key to hold for the wheel. Any Unity Input System path. Needs a restart. |
| Controls | `WheelSensitivity` | 1 | How far the mouse moves the wheel's pointer. |
| Wheel | `NamesPerRing` | 8 | Teammate names on the second ring before a third ring starts. |
| Wheel | `Opacity` | 0.3 | How solid the wheel's slices are, from 0.1 (almost see-through) to 1 (solid). The card in the middle is always solid. |
| Colours | `Ship`, `MainEntrance`, `ClosestExit`, `Loot`, `Teammate` | Cyan, Green, Yellow, Orange, Pink | Each line's colour. `Custom` uses the matching `…Custom` hex code. |
| Line | `Width` | 0.08 | Line width in metres. |
| Line | `RefreshSeconds` | 0.5 | How often lines are recalculated. |
| Line | `TimeoutSeconds` | 0 | Turn a line off after this long. 0 means it stays on until you turn it off. |
| Line | `ArrivalDistance` | 3 | A line hides while you're this close to its destination, and comes back when you walk away. The ship line hides while you're inside the ship. Loot lines never hide. |
| Line | `ShowReadout` | true | Show destinations and distances on screen. |
| Line | `OffScreenArrows` | true | Show edge arrows when a line is out of view. |
| Paths | `LootCandidates` | 16 | How many nearby items get a walking-distance check. |

## Compatibility

- **Client-side only.** Registers with [LobbyCompatibility](https://thunderstore.io/c/lethal-company/p/BMX/LobbyCompatibility/), when it's installed, as client-only.
- **Big lobbies.** Built to work with mods that raise the player limit: the teammate list grows with the lobby.
- **Modded moons and interiors.** Should work wherever the game has a NavMesh, with the gap handling described under Features.
- **Mimics.** Fake doors from the Mimics mod aren't real exits, so Waypoint shouldn't path to them. Not yet confirmed in the game.

## Status and known limitations

Early: version 0.5.0. Only the first version (0.1.0) has been tried in the game. These haven't been yet: the new wheel look, line colours, the loot ring, several lines at once, edge arrows, and the Mimics behaviour above. See [CHANGELOG.md](CHANGELOG.md) for what each version added.

Known limitations:
- **The Company moon (Gordion)** has no NavMesh in the base game, so lines there are straight and distances approximate.
- **Quicksand and deep water** aren't avoided. The game's NavMesh doesn't know about them.
- **Paths can use links only enemies use** (jumps and climbs), because Waypoint searches every NavMesh area.
- **Mineshaft interior:** lines that need the elevator may stop at it.
- **Windows only.** It has only been built and played on Windows.

## Install

There's no prebuilt download yet; a Thunderstore package is planned. For now, build it (see [Building](#building)), then copy `src/Waypoint/bin/Release/net472/Waypoint.dll` into `BepInEx/plugins/Waypoint/` in your r2modman or Thunderstore Mod Manager profile.

Waypoint has no required dependencies besides [BepInEx 5](https://thunderstore.io/c/lethal-company/p/BepInEx/BepInExPack/).

## Building

The project compiles against the game's own DLLs and those of mods you already have installed, so nothing is downloaded and no game files are included in this repository.

You need Windows, the [.NET SDK](https://dotnet.microsoft.com/download) (any recent version), Lethal Company, and a mod manager profile with BepInEx. LethalSettings, LethalConfig and LobbyCompatibility are needed to compile, though not to play.

First, tell the build where your game and profile are. Copy `src/Waypoint/Waypoint.Local.props.example` to `src/Waypoint/Waypoint.Local.props` and fill in your paths:

| Property | What it points at | Default if not set |
|---|---|---|
| `GameDir` | Your Lethal Company folder | `C:\Program Files (x86)\Steam\steamapps\common\Lethal Company` |
| `MainProfile` | A profile with BepInEx and LethalSettings | `%APPDATA%\r2modmanPlus-local\LethalCompany\profiles\Default` |
| `ExtraProfile` | A profile with LethalConfig and LobbyCompatibility | the same as `MainProfile` |

The defaults are r2modman's. The Thunderstore Mod Manager keeps its profiles in a different folder, so point `MainProfile` there if you use it. `Waypoint.Local.props` is in `.gitignore`, so your paths stay on your PC. Then build:

```
cd src/Waypoint
dotnet build -c Release
```

The DLL lands in `src/Waypoint/bin/Release/net472/Waypoint.dll`. If the game, BepInEx or one of the three mods above can't be found, the build stops with a message saying which. You can also pass any of these properties on the command line, e.g. `dotnet build -c Release -p:GameDir="D:\Games\Lethal Company"`.

The version is set in one place, `<Version>` in `Waypoint.csproj`.

## Feedback

Bug reports are welcome as [GitHub issues](https://github.com/Phunkyio/Waypoint/issues). Please include BepInEx's `LogOutput.log` and your mod list. This is a hobby project, so replies may be slow. If you'd like to contribute code, open an issue first to talk it through. Contributions are accepted under GPL-3.0.

## License

Copyright (C) 2026 Phunkyio

[GNU General Public License v3.0](LICENSE). You can use, change and share Waypoint, but anything you release that's built on it must also be shared under GPL-3.0, with its source.

Waypoint is a fan-made mod, not affiliated with Zeekerss or Lethal Company. Other mods named here belong to their authors.
