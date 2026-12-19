# Changelog

All notable changes to Waypoint are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

Versions before 0.5.0 were local builds and aren't in this repository's history.

## [Unreleased]

Not yet tried in the game.

### Changed
- The wheel has a new look: a see-through ring of slices, each with an icon, its name and distance, and an edge in its line's colour (brighter when that line is on). A solid card in the middle shows whatever the pointer is on: the full name, the distance, and what letting go will do. Teammate names and the loot choices sit in an outer ring of their own slices. Everything is still drawn in code, so there's no asset bundle.
- The wheel's first ring reaches a little further out (to match the new drawing), so the teammate and loot rings open a little later as you push outward.

### Added
- `Wheel.Opacity` setting (default 0.3): how solid the wheel's slices are, from almost see-through to solid. It's in LethalConfig and LethalSettings too.

## [0.5.0] - 2026-12-19

First version in this repository. Not yet tried in the game.

### Changed
- The plugin ID is now `Phunkyio.Waypoint` (was `gamestudio.waypoint`), so the settings file is now `BepInEx/config/Phunkyio.Waypoint.cfg`. Settings from earlier versions aren't carried over.
- Ranking loot reuses the walks to the facility doors and runs once per wheel refresh, instead of up to twice per refresh with every walk repeated per item.
- Very long routes are drawn with fewer points instead of being cut off after 500 m.
- LethalSettings now also shows `RefreshSeconds`.

### Fixed
- Turned-off lines left hidden objects and materials behind for the rest of the session; they are now destroyed.
- Lines carried over into the next lobby after leaving a game; they're now cleared when you leave.
- Picking "Closest loot" on the wheel's first ring while a loot line was on moved the line to the closest item instead of turning it off.
- With two or more teammates, the first-ring Teammate slot couldn't turn the teammate line off.
- A teammate line silently followed whoever took a departed teammate's lobby slot; it now says they left, and picking the new player moves the line to them.
- A dead teammate with no body, or a hidden one, pointed at a stale spot; it now says "no body".
- The camera could stay locked if Waypoint was unloaded while the wheel was open.

### Added
- README, GPL-3.0 license and this changelog.
- `Waypoint.Local.props.example`: copy it to `Waypoint.Local.props` to tell the build where your game and mod manager profile are. The build stops with a clear message when the game, BepInEx or a needed mod can't be found.

## [0.4.0] - 2026-12-19

Not yet tried in the game.

### Added
- Edge arrows: when a line heads behind you or out of view, an arrow at the left or right edge of the screen, in that line's colour and labelled with its destination, shows which way to turn.
- Setting `Line.OffScreenArrows` (default on), also in LethalConfig and LethalSettings.

## [0.3.0] - 2026-12-19

Not yet tried in the game.

### Added
- Several lines at once: ship, main entrance, closest exit, loot and teammate each have their own line, and any of them can be on together.
- A colour for each destination, in the `[Colours]` section (`Ship`, `MainEntrance`, `ClosestExit`, `Loot`, `Teammate`, each with a `…Custom` hex code). Defaults: cyan, green, yellow, orange, pink.
- Loot lines move on to the next closest item when the item they point at is picked up, by you or anyone else.
- The wheel puts a dot in the line's colour on anything that's on.
- The readout lists every active line.

### Changed
- Picking a destination toggles its line: pick it again to turn it off. The wheel's centre turns every line off.
- Lines no longer clear on arrival. They hide while you're within `Line.ArrivalDistance` of the destination (or inside the ship, for the ship line) and come back when you walk away. Loot lines never hide.
- Lines stay on between rounds. They're hidden in orbit and while you're dead.
- `Line.TimeoutSeconds` now turns a line off, rather than hiding the only line.

### Removed
- `Line.ColorPreset` and `Line.Color`, replaced by the per-destination colours. Old values in an existing config file are ignored.

## [0.2.0] - 2026-12-19

Not yet tried in the game.

### Added
- Line colour choice: `Line.ColorPreset` (Cyan, Green, Yellow, Orange, Red, Pink, Purple, Blue, White or Custom), in both menus. Custom uses the hex code in `Line.Color`. Changes show straight away.
- Loot ring: pointing at Closest loot and pushing outward offers Nearer, Closest and Further, each with the item's name and walking distance.

### Changed
- `Paths.LootCandidates` default raised from 8 to 16, so Nearer and Further have more items to step through. Existing config files keep their saved value.

## [0.1.0] - 2026-12-19

First version. Tried in the game.

### Added
- Hold-to-open wheel (default key Y) with walking distances.
- Destinations: ship, main entrance, closest exit (or closest entrance when outside), closest loot (scrap inside the facility only, skipping held items and items on the ship), and a teammate.
- Teammate ring with walking distances; dead teammates in red; a third ring past `Wheel.NamesPerRing` names.
- Routes through facility doors: when the destination is on the other side of the walls, the door with the shortest total walk is used.
- Path line on the floor, following slopes. NavMesh gaps are bridged with a faint straight line, and the distance is marked approximate (`~42 m`).
- On-screen readout of the destination and its distance.
- Line settings: `Line.Color` (hex), `Line.Width`, `Line.RefreshSeconds`, `Line.TimeoutSeconds`, `Line.ArrivalDistance`, `Line.ShowReadout`.
- BepInEx config file, also shown in LethalConfig and LethalSettings when installed.
- Registers with LobbyCompatibility as client-only, when installed.
