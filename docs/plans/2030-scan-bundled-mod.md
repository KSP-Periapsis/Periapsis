# 2030: the scan map as a bundled mod, and the instruments folded into it

Status: done on branch `2030-scan-bundled-mod`, cut from `origin/main` at `f6450916` (plan 2029). Not pushed. Numbers in the Outcome at the end.

## Goal

Two owner decisions (2026-11-24):

1. Our scan map (the scan map windows that show what the SCANsat mod's map shows: `ScanMapWindow`, `ScanSmallMapWindow`, their rail
   tools, the station's top-bar button, and the overlays the 3D map draws for a scanned layer) becomes a bundled mod, `ScanMap`, like the
   flight readouts (plan 2029) and the alarm clock (plan 1808): on by default, a tick box on the Mods page, documented in its own README.
   A player who installs SCANsat can switch ours off.
2. The "Scan instruments" window (rail tool `scaninstruments`, plan 1416) was never approved. Its rail button goes, and its readout
   (place, altitude, terrain, slope, biome, resources, nearest anomaly under the craft) is folded into the scan map window as a compact
   section. Fewer rail buttons.

## What moves into the mod (`mods/ScanMap`)

| From (`origin/main`) | To | Notes |
|---|---|---|
| `godot/Scripts/Ui/ScanMapWindow.cs` (`ScanMapWindow`, `ScanMapCanvas`) | `mods/ScanMap/Head/ScanMapWindow.cs` | Unchanged apart from the instruments section and the namespace. |
| `godot/Scripts/Ui/ScanSmallMapWindow.cs` | `mods/ScanMap/Head/ScanSmallMapWindow.cs` | Unchanged apart from the namespace. |
| `godot/Scripts/Ui/ScanMapPicture.cs` (`ScanMapGrounds`, `ScanMapStyles`, `ScanMapPicture`) | `mods/ScanMap/Head/ScanMapPicture.cs` | Unchanged. The boot still sets `ScanMapStyles.InstallRoot` and `ScanMapWindow.ExportFolder`. |
| `godot/Scripts/Map/MapView.ScanOverlay.cs` (the scanned ground on the bodies, its Overlays rows) | `mods/ScanMap/Head/ScanMapBodyOverlay.cs` | Now an `IModMapLayer` (seam 3). Its rows still go to the map's Overlays tool. |
| `godot/Scripts/Ui/OverlaysPanel.cs` (`OverlayEntry`, `OverlayRegistry`) | `godot-modapi/Ui/OverlayRegistry.cs` | Moved unchanged, same namespace, so a mod can register its rows (seam 4). |
| `godot/Scripts/Ui/BugReporter.cs` (`ExternalOpen`) | `godot-modapi/Ui/ExternalOpen.cs` | Moved unchanged: the bug reporter and the scan map's "Open folder" both use it. |
| `godot/Scripts/Ui/ToolRail.cs` (`ScanMapId`, `ScanSmallMapId`, `ScanInstrumentsId` and their entries) | gone; the mod's tools (seam 2) | The two window tools keep their place (in front of Messages) through `RailBefore`. |
| `godot/Scripts/Ui/ScanInstrumentsPanel.cs` | deleted; its rows and texts move to `mods/ScanMap/Head/ScanInstrumentsSection.cs` | A section of the map window, not a window. Its rail button is gone. |
| `godot-modapi/Ui/ToolIcons.cs` (`ScanMap`, `ScanSmallMap`, `ScanInstruments` icons) | the mod's own SVG in `ScanMapHead.cs` | The mod draws its own icons, as the clock does. |
| `godot/Scripts/Tracking/TrackingStationView.cs` `BindScanMap` (a hand-built top-bar button) | the station's mod tools (`BindAlarms` already makes one top-bar button per station tool) | The station's window starts on the home body (`DefaultToHomeBody`, plan 1482); the factory reads the screen from `ModToolSite.Surface`. |
| (new) | `mods/ScanMap/Sim/ScanMapMod.cs` | `IPeriapsisMod`: id `ScanMap`, display name `Scan map`, `Bundled` true. No sim state of its own. |
| (new) | `mods/ScanMap/Head/ScanMapHead.cs` | `IModUiHead`: the two tools, the body overlay layer, no scenario. |
| (new) | `mods/ScanMap/README.md` | What the mod is, how to switch it off, what it reads, the seams it uses. |
| `mods/Mods.props`, `mods/Heads.props` | one line each | |

## What stays in core, and why

- **The scan coverage simulation**: `sim/Scanning` (`ScanCoverageStore`, `ScanPass`, `ScanBigMap`, `ScanPalettes`, `ScanInstruments`,
  `ScanProbe`), `DemoFreePlaySession.ScanMap*`, `DemoFreePlaySession.ScanInstruments`, and their sim tests. Parts scan, the coverage is
  saved, and contracts and science read it. Parts and saves depend on it, so a switched-off mod must not change what a save holds.
- **The scan parts and the contracts that use coverage** (`sim/Contracts`, the 1402 scanner modules).
- **The map's own scan bookkeeping that the core reads**: nothing. The map gets the overlay as a mod layer; the core map has no scan
  code left.
- **The harness phase** (`godot/Scripts/Harness/Map/MapCheck.ScanMap.cs`) stays in core: it drives the Hud and the map internals, so
  it is adapted in place rather than moved (see Harness).

## Seams

1. **Bundled-mod switch** (plan 2029): already there. `IPeriapsisMod.Bundled`, `ModPlugins.Installed`; `ModHeads` skips the head of a
   switched-off mod. Nothing new.
2. **Mod tools on the flight rail and the station** (plan 1808 passes A and B): already there (`ModToolContribution`, `RailBefore`,
   `ModToolWindows`, the station's top-bar buttons of `BindAlarms`). The mod uses them as they are: the big map and the small map on
   `Flight`, the big map on `Station`. Not new.
3. **Mod map layers** (NEW: `godot-modapi/Mods/ModMapLayers.cs`). A mod head lists `IModMapLayer` objects in `IModUiHead.MapLayers`
   (default empty). The map builds them once (`MapView`) and calls `Update(world)` each frame where the scan overlay was updated before.
   An `IModMapHost` (the map implements it) gives a layer what it needs from the map and no private field: the session, the focus
   body, a body's root node (`BodyRoot`), the layer mask and the shell scale, the Overlays registry, and the stock abundance switch
   (`StockAbundanceOn`, which a resource layer takes while it is on). Why needed: the scanned ground is drawn on a body's sphere and
   listed in the Overlays tool, and only the map's internals could do that before.
4. **Overlay registry for mods** (NEW, part of seam 3): `OverlayEntry` and `OverlayRegistry` move from `godot/Scripts/Ui/OverlaysPanel.cs`
   to `godot-modapi` unchanged, so a layer can register its rows. No behaviour change.
5. Not used: flight panels (plan 2029, the scan map is a window) and harness scenarios (plan 1532; the scan map check stays in core).

## The folded instruments section

`ScanMapWindow` gets a section under the coverage line: the eight rows of the old instruments window (body, position, altitude,
terrain, slope, biome, resources, anomaly), in a grid of four columns (label, value, label, value). It reads
`DemoFreePlaySession.ScanInstrumentsOf()` on the window's own refresh, the same cadence as the old panel (four times a second while
the window is shown). Each row's text is the old panel's text for the same reading: the same rules (`not scanned`, `none revealed`,
`no body`, the same number formats), now taken from `#PERI_scan_ins_*` keys whose English values are the old texts.

The old rail button (`#PERI_tool_scan_data`) and its tooltip key are removed from the seven string files, after a grep shows only the
rail reads them. The window is taller by the section's height (its `Fit`).

## Strings

New keys in the seven `data/Strings` files: the section's heading and eight row labels, `no body`, `not scanned`, `none revealed`, the
anomaly line and the degree word. The mod's display name `Scan map` stays a literal, as the readouts' name did in plan 2029.

## Harness

- `-harness map -site orbit`, `PERIAPSIS_MAP_PHASE=scanmap` (`MapCheck.ScanMap.cs`, adapted in place). Steps 251 to 262 as before, with
  the scan map tool looked up by its new rail key. Steps 263 and 264 now check the section of the window: step 263 checks that no
  `Scan data` rail button exists (and records it), step 264 reads the section's eight rows into the same `scanInstruments` report keys as
  before, and checks the same coverage rules. Steps 265 on are unchanged.
- Mod on (the default): the whole phase runs; the PNG `scaninstruments.png` is the window with the section.
- Mod off (`-bundled-disable ScanMap`): the fixture still runs; the phase checks that no scan map or small-map rail button exists, no
  window (`Hud.ScanMap` and `Hud.ScanSmallMap` are null) and no scanned-ground row on the Overlays tool, takes a picture
  (`scanmap-off.png`), and passes.
- Baseline: the same phase run on a worktree of `origin/main` (`f6450916`), the `scanInstruments` block compared value by value.

## Tests

- `ModBoundaryTests` (data tests): not extended to `mods/ScanMap` yet; its members still need doc comments (see Outcome).
- `BundledModsTests`: a fact that the scan map is bundled and that a switched-off list removes it.
- The quick tier and both builds with `--no-incremental`: 0 warnings. The sim scan tests are unchanged.

## Acceptance

- Mod on: the scan map window opens from its rail tool and shows the eight rows with the texts the old instruments window showed at the
  same spot (baseline numbers); no `Scan data` rail button in either build.
- Mod off: no scan map or small-map rail button, no window, no scanned-ground rows; the rest of the rail is unchanged.
- Station: the scan map button in the top bar opens the window, starting on the home body.
- Map: the scanned layers draw on the bodies as before.

## Outcome (2026-11-25, branch `2030-scan-bundled-mod`, not pushed)

**Status: done as planned, with the deviations below.**

**What moved.** The scan map windows, the picture code, the small map, the body overlay and the instruments are `mods/ScanMap` (Sim and Head, id `ScanMap`,
bundled, on by default). The rail's three scan entries and their icons are the mod's two tools (the big map on flight and station, the small map on flight; both
`Floating`, in front of Messages). `ScanInstrumentsPanel` is deleted; its eight rows are a section of the big map (`ScanInstrumentsSection`), read four times a second
as before. `OverlayEntry`/`OverlayRegistry` and `ExternalOpen` moved to `godot-modapi` unchanged. The station's scan map button comes from the station's mod tools.
Stays in core: `sim/Scanning`, the scan parts and contracts, `DemoFreePlaySession.ScanMap*`/`ScanInstruments`.

**Seams added (generic).** `IModMapLayer` and `IModMapHost` (`godot-modapi/Mods/ModMapLayers.cs`), `IModUiHead.MapLayers`; the map (`MapView.ModLayers.cs`)
implements the host and builds the layers once. `ModToolContribution.Floating` and `ModToolWindows.StackedWindows`: the floating maps are not stacked in the
tool column (the Hud and the station's Place use it), so their placement is as before. `ToolRail.HasButton` (`ButtonFor` throws for an id the rail does not list).

**Deviations from the brief, said plainly.**
- The harness phase stays in core (`MapCheck.ScanMap.cs`, adapted in place), not in the mod: it drives the Hud and the map internals. A mod-off branch in it checks
  the absence (rail tools, window, scanned-ground rows) and passes.
- The mod's folder is not yet under the boundary test (`ModBoundaryTests`, the doc comment on every member). `mods/ScanMap` has 133 declarations without a doc
  comment, most of them in the moved windows (`ScanMapWindow` 71, `ScanSmallMapWindow` 21, `ScanMapPicture` 14, `ScanMapBodyOverlay` 24, `ScanInstrumentsSection` 2,
  `ScanMapHead` 1). The new files document their public surface; the rest is a follow-up, and the test is not extended until it is done.
- The tooltip of the big map's rail button is the flight one for both screens (one tool, one tooltip key); the station's tooltip key was removed with the old
  station button (`#PERI_ts_scan_map_what_the_scanners_have_cove`, seven languages). The old `#PERI_tool_scan_data` keys were removed too.
- The station's top-bar button is named `scanmapButton` (the mod tool's button name), not `ScanMapButton`; the harness reads it through the view's property.

**Harness numbers** (`-harness map -site orbit`, `PERIAPSIS_MAP_PHASE=scanmap`, `--resolution 1600x900`, `--max-fps 30`, `PERIAPSIS_QUALITY=0`, background, fresh run folders):
- Baseline `origin/main` (`f6450916`, worktree): exit 0, every check passes, `detailRebuilds` 1, `detailTexelsWrong` 0.
- Branch, mod on (final run): exit 0, no check fails, `detailRebuilds` 1, `detailTexelsWrong` 0. `railToolListed` false (the "Scan data" button is gone), `sectionInWindow` true,
  the eight rows as text: body Kerbin, position 3.682 N 164.562 E, altitude 200.0 km, terrain -1194 m, slope 0.4 deg, biome Water, resources Ore 11.6 %, anomaly
  none revealed. The rows and the rules are the old ones; the values are a reading of the same flight at another point of its orbit (the baseline run's row reads
  3.652 N 164.566 E, terrain -1194 m, slope 0.5 deg, Ore 11.5 %: the vessel had moved between the two runs, which is real time, so the readings are not identical).
- Branch, mod off (`-bundled-disable ScanMap`): exit 0; `modOn` false, no scan map rail tool, no small-map tool, no "Scan data" tool, 0 scanned-ground rows, no
  window. The rail shows the stock tools only.
- Two earlier branch runs failed the hi-def and export checks (`no hi-def picture`, `Exporting...`). Cause: step 263 opened the big map to read the section, and step
  267 toggled it closed with its rail button. Fixed by closing it at step 265 (the state the old instruments panel left). Not a timing problem.

**Tests.** `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors. Quick tier:
Data `Passed! 1376, 0 failed` (after the string change; it found the unused station tooltip key, now removed), Sim `Passed! 6201, 1 skipped, 0 failed` (before the final
harness and mod edits; the sim is not changed since). New fact: `BundledModsTests.The_scan_map_is_a_bundled_mod_that_a_switched_off_list_removes`.

**Strings.** `#PERI_scan_ins_*` (21 keys: the section's title, rows, words and formats) in all seven languages; `#PERI_tool_scan_data(_tip)` and
`#PERI_ts_scan_map_what_the_scanners_have_cove` removed from all seven.

**Pictures** (copies in the session scratchpad): `p2030-mod-on-scaninstruments.png` (the window with the section, mod on), `p2030-mod-on-scanmap.png`,
`p2030-mod-off-rail.png` (the rail with the mod off: no scan tools), `p2030-baseline-scaninstruments.png` (the origin/main window with its own panel on the rail).
