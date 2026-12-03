# Plan 1798: SCANsat's map windows on the native host

**Status:** partly done (see Outcome). **Branch:** `mod-scansat-map` (from `experimental-native-modssupport` at 8b102162), squashed into `experimental-native-modssupport`. Never `main`.
**Builds on:** 1795 (SCANsat's DLL in a flight: coverage works, windows did not draw), 1629 (the SCANsat stand-ins), 1400 to 1406 and 1443 (the scan maps as the mod shows them).

## Goal

SCANsat's own windows draw in a flight: the small map and the big map, with the scanned coverage painted. Fixed generically: no mod name in core.

## Cause (measured)

1. The log's "GetVisualMapTexturesForBody returned a null material for body Kerbin" came from SCANsat's `LoadVisualMapTexture`, which reads the body's scaled-space renderer. The stand-in body had none (`ScaledSpaceFader.r` was a bare field, nothing made the renderer), so the visual map had no texture.
2. The SCANsat window the scenario had shown is not the map. It is SCANsat's toolbar (`Canvas:SCAN_Toolbar`, 47 px wide): six toggles, one per map or panel. The scenario pressed only the rail button, which opens the toolbar.
3. With the texture fixed, the toolbar still does not open a map. At the toolbar's first toggle click (8 s, in the scenario) no map canvas appears. At that moment SCANsat's controller holds `_mainMap` but not `_bigMap`, `_zoomMap`, `_instruments`, `_overlay` or `_settings` (all null, read by reflection), and the toolbar's setup throws a NullReferenceException in `SCANappLauncher.get_ZoomMap` (logged once, by the host). Why the controller does not create the big and zoom maps is not found (see Not done).

## Change

- `modhost/Runtime/ScaledSpaceTextures.cs` (new): a stock body's scaled-space colour map, from the install's texture catalogue (the diffuse name `BodyTextureNames` gives the body, found by `StockBodyConfigGenerator.BodyIdByName`). The largest mip no wider than 2048 is decoded (the head's colour maps are 2048 wide too): Kerbin's 8192 x 4096 BC7 map decodes a sixteenth of its blocks. The catalogue index is built on a worker at world start (`Preload`); a body's map is decoded once on the first request and kept.
- `modhost/Stubs/Assembly-CSharp/World.cs`: `ScaledSpaceFader.r` is a property. It makes a `MeshRenderer` on the body's scaled object, its material's main texture the body's map, on the first read (`PeriapsisMainTexture` supplies the map; no map, no renderer). The renderer is made when the body is made, because SCANsat asks the object for its renderer rather than the fader.
- `modhost/Runtime/NativeWorld.cs`: `Body(name)` sets the fader's map for the body; the catalogue index starts when the world is built.
- `modhost/Tests/ScaledSpaceFaderTests.cs` (new, quick tier, 2 tests): the renderer is made once, with the map as its main texture; a body with no map has none.
- `godot/Scripts/Harness/Flight/ScansatFlightCheck.cs`: at the map picture the scenario logs every GUI window (frame, owner, element kind, size, key, picture size) so a run shows what is open.
- `sim/Docs/ModCompatibilityNotes.cs`: the SCANsat note says what is drawn and what is not (the status word stays "Works": the coverage and the saves work).

## Outcome

Measured with `-harness scansat-flight -install <copy> -mods SCANsat,KerbalEngineer -craft <scanner craft> -site orbit -orbit-alt 100000 --max-fps 30`, copy from KSP-modtest with the reference `PartDatabase.cfg`:

| Check | Before | After |
|---|---|---|
| "returned a null material for body Kerbin" lines | 2 | 0 |
| Load to flight (s) | 44 (run 2, lazy body maps) | 41 (final run, decode of the mip) |
| Load with the full 8192 x 4096 map decoded (not kept) | - | 96 (measured once, the reason for the mip) |
| SCANsat's toolbar | strip, 6 toggles | same (the NRE in `get_ZoomMap` still logged once) |
| SCANsat map window in the flight picture | none | none (open) |

Quick tier: ModHost.Native 111 of 111 (2 new), Data 1320 of 1320, Sim 6187 of 6188 (1 skipped, an install-tier case, no failure). `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

Pictures: `C:\tmp\scm-shots\scansat-flight-map.png` (40 s, the rail button pressed at 5 s, toolbar open, no map) and `scansat-flight-engineer.png` (46 s); log `scansat-flight-godot.log`. The map picture shows the toolbar as a narrow strip at the top right with its six toggles empty, no map and no coverage. The SCANsat coverage numbers are in the log (scanning True); the picture does not show coverage because no map is open.

## Not done (open)

- SCANsat's maps do not open from the toolbar in a flight. The controller's `_bigMap` and `_zoomMap` are null after `Start` (`_mainMap` is set). Next step: find where SCANsat creates the big and zoom maps (its toolbar toggle handler, or the controller's update) and what fails there. That needs the mod's own control flow, not guesses; the host swallows listener exceptions silently in the canvas path (`UnityEvent.Invoke` of runtime listeners is not guarded), which hides the failure. A guarded invoke with a log line is the first thing to add.
- The toolbar's NullReferenceException in `SCANappLauncher.get_ZoomMap` (once per toolbar open).
- A mod body with its own colour map (Kopernicus, planet packs) is not given a scaled map: only the stock bodies in `BodyTextureNames` are.
- Tool rail clipped at the bottom edge at 1152x648 (plan 1795's note, unchanged).
