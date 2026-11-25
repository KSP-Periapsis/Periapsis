# Scan map (bundled mod `ScanMap`)

The scan map as a bundled mod (plan 2030): the big scan map window, the small scan map, the scan instruments (the ground under the vessel, shown
as a section of the big map) and the scanned ground drawn on the bodies of the map, with its rows in the Overlays tool. The scanning itself
(parts that scan, the coverage they reveal, the contracts and the science that use it) is the core's: a save holds the coverage whether or not
this mod is on.

It was part of the flight, the tracking station and the map until plan 2030 and is now a bundled mod, the same way the flight readouts are
(plan 2029, `mods/Readouts`) and the alarm clock is (plan 1808, `mods/AlarmClock`).

## Switching it off

On the start menu's Mods page, the **Bundled mods** section has one tick box per bundled mod. Untick **Scan map** and restart (the change takes
effect on the next start). With it off:

- the big scan map is not on the flight's tool rail, nor in the tracking station's top bar;
- the small scan map does not open (it has no rail button; the big map's icon button opens it);
- the scanned ground is not drawn on the bodies, and no scanned-ground row is listed in the Overlays tool;
- the instruments are not shown (they are a section of the big map);
- nothing else changes: the coverage the scanners reveal is still kept in the save, and the rest of the rail stays as it is.

The saved switch is `DisabledBundledMods` in the Godot head's section of the settings file. A harness run can switch the mod off with
`-bundled-disable ScanMap` (a comma-joined list of ids), which is read before any mod.

## What is where

| Path | What it is |
|---|---|
| `Sim/ScanMapMod.cs` | The entry the core finds: the id `ScanMap`, the display name, and `Bundled` (on by default, a tick box on the Mods page). No simulation of its own. |
| `Head/ScanMapHead.cs` | The head: two tools (the big map on the flight rail and the station's top bar; the small map with no rail button, `RailButton` false), the map layer, the icons. |
| `Head/ScanMapWindow.cs` | The big map: body and layer choosers, the palette, the hi-def zoom, the exports, the icon button that opens the small map (the flight wires it), and the instruments section under the coverage line. |
| `Head/ScanInstrumentsSection.cs` | The instruments: place, altitude, terrain, slope, biome, resources and the nearest revealed anomaly under the controlled vessel. Each row only where its scan covers the cell. |
| `Head/ScanSmallMapWindow.cs` | The small map: the body under the controlled vessel, four layers, the vessel markers and the ground track. |
| `Head/ScanMapPicture.cs` | The pictures: the ground of each body (built once on a worker), the colour files of the scanner mod read from the install, and the picture made on a worker. |
| `Head/ScanMapBodyOverlay.cs` | The scanned ground on the map's bodies: one layer at a time, laid over a body where the scan covered the cell, with its rows in the Overlays tool. |

## The seams it uses

- `IPeriapsisMod.Bundled` and the switch in `ModPlugins` (`Installed` is the enabled set; `Discovered` is every mod found).
- `IModUiHead.Tools` (`ModToolContribution`), with `Floating` for the two maps: they place themselves and are not stacked in the tool column
  (`ModToolWindows.StackedWindows`). `RailBefore` keeps the big map's button where the stock scan tools were, in front of Messages.
  `RailButton: false` on the small map: its window is made and opened by the big map's icon button, with no button on the rail (plan 2044).
- `IModUiHead.MapLayers` (`IModMapLayer`), built and updated by the map, which gives the layer what it draws on through `IModMapHost`
  (`godot-modapi/Mods/ModMapLayers.cs`): the session, the body's sphere, the layer mask and shell scale, the Overlays registry, and the stock
  abundance overlay's switch.
- `OverlayRegistry` (`godot-modapi/Ui/OverlayRegistry.cs`): a layer registers its rows; the map's Overlays tool lists them.

The core's own scan code (`sim/Scanning`, `DemoFreePlaySession.ScanMap*`, `DemoFreePlaySession.ScanInstruments`) is not in the mod.

## Writing a map layer of your own

Copy `ScanMapBodyOverlay.cs`: it implements `IModMapLayer`, takes the map as its `IModMapHost` in `Attach` (where it registers its rows), and
updates its meshes in `Update`, which the map calls every frame it updates its bodies. Keep heavy work on a worker and look at what changed at a
lower rate, as the scan overlay does (twice a second).
