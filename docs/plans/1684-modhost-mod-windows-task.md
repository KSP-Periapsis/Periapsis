# 1684 task: modhost mod windows as a player uses them

Plan: `1684-modhost-mod-windows.md`. Branch `1684-modhost-mod-windows` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] SCANsat's big map driven by a harness mode (`-mods-scansat-windows`): drop-downs (map type, body, projection, resource), the seven layer toggles.
- [x] Canvas stand-in: a control's child that holds controls of its own (a drop-down list opened under the toggle pressed) is walked and answers;
  a control's caption reads the text-mesh stand-in too.
- [x] Rich-text tags stripped from captions, labels and titles in the GUI model (`RichTextMarkup`), typed text kept.
- [x] The autopilot menu's "lost first click": cause found, harness retry removed (each click must toggle the readout at once).
- [x] The general window sweep (`-mods-window-sweep`): every toolbar button and every button/toggle of every mod window clicked once, recorded.
- [x] Diagnostics: answers taken/dropped per input (`LastInputTaken`/`LastInputDropped`), windows seen per pass, `CanvasTree`, `DumpComponents`.
- [x] Tests: `CanvasUiTests` (list under a toggle; rich text).

## Runs
Corpus copy `C:/tmp/mc1684` (install data, `Squad` and the mods named), `--max-fps 30`, `--audio-driver Dummy`, temp saves and settings, `PERIAPSIS_QUALITY=0`.
- `editor-part-mods -mods-scansat-windows` (`PERIAPSIS_MODHOST_NATIVE_MODS=SCANsat`): passed, exit 0. Map Type: Altimetry, Slope, Biome, Visual, picked
  Slope, title Altimetry -> Slope; Celestial Body: Moho, Kerbin, picked Moho, title Kerbin -> Moho; Projection: Rectangular, KavrayskiyVII, Polar, picked
  KavrayskiyVII, grid picture repainted; every list closed after its choice. Resource: not shown (the mod's list holds 1 resource). Layers 7 of 7 flip
  (grid and resource change the layout, the rest the painting). 0 mod exceptions.
- Before the canvas fix: a drop-down toggle turned on, no list drawn (`CanvasTree`: `SCAN_DropDown` with three buttons under `Projection_Button`).
- `editor-part-mods -mods-flight-computers` on the reused copy: passed, exit 0; `Toggle value=0 open=False`, one click `open False -> True` (taken 1,
  dropped 0), 0 mod exceptions. Before (runs b to i): the entry read `Toggle value=1`, the readout drawn in passes 84 to 299 of 299, `Enabled` True -> False
  on the click; the run on the fresh copy (a) opened it with one click.
- `editor-part-mods -mods-window-sweep` (`000_ClickThroughBlocker,001_ToolbarControl,MechJeb2,MechJebForAll,KerbalEngineer,TriggerTech,SCANsat,
  DMagicOrbitalScience,NearFuture{Electrical,Solar,Spacecraft,Propulsion,LaunchVehicles},DynamicBatteryStorage`): exit 0, 7 toolbar buttons, 49 windows,
  397 clicks and 86 skipped, 0 not taken.

| Mod | Windows | Controls clicked | Did nothing visible | Notes |
|---|---|---|---|---|
| Autopilot (MechJeb2) | 28 | about 300 | about 50 (settings toggles) | every menu entry opens its window; target windows throw every frame (`ITargetable`) |
| Flight engineer | 1 (display stack) | 8 | 0 | its toolbar press shows nothing new (the stack is already up) |
| Alarm clock | 3 | 65 | 9 | |
| Battery monitor | 1 | 3 | 0 | |
| SCANsat | 7 | 88 (31 skipped) | 7 | flight main map biome mode throws every frame (`buildBiomeCache`) |
| DMagic, Near Future | 0 | 0 | | no part of theirs on the Kerbal X: no window |
| Aerodynamics (FAR) | | | | covered by `-mods-aero-windows` (plan 1652), not rerun |

  Which click threw is not separable: the exception count rises every frame from windows already open. Exceptions over the run: about 31,600 autopilot `ITargetable` calls (`EntryPointNotFoundException`), 383 SCANsat `buildBiomeCache`,
  about 800 autopilot attitude controller `Math.Sign` (NaN, no target).
- Quick tier: ModHost **43/43**, Data **1,349/1,349**, Sim **6,137/6,138** (1 skipped). `CanvasUiTests` 8/8 (2 new facts, one with 4 rich-text cases).
- `--no-incremental`: `Periapsis.sln` and `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.
