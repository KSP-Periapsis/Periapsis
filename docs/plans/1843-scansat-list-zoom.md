# 1843: SCANsat's Celestial Body list and the zoom map's dark rectangle

**Branch:** `1843-scansat-list-zoom` (from `1837-missing-members`). **Builds on:** 1811 (the big and zoom maps open; its shader hunk is taken here), 1814 (the dark rectangle and label, diagnosed there, not fixed).

## Problem (a): "the Celestial Body list closed after the choice"

Harness `editor-part-mods -mods-scansat-windows` failed two checks: "the Celestial Body list opened with its choices: 1" and "the Celestial Body list closed after the choice".

**Cause (measured, not in the host).** SCANsat's body drop-down lists only bodies it holds data for (`SCANUtil.RecursiveCelestialBodies` keeps a body only when `getData(body)` is not null). A new game holds data for the home body alone (`SCANcontroller.Start` adds `Planetarium.fetch.Home`), so the list is `Kerbin`. The check then could not pick a different body: its fallback found no second item, so it sent no click and the list stayed open, which the check reads as "did not close".

**Fix.** The harness gives the Mun SCANsat data the way a visit does (`SCANcontroller.addToBodyData` with a new `SCANsat.SCAN_Data.SCANdata`, through reflection, as `SCAN_UI_BigMap.setBody` does). `VisitScansatBody` in `godot/Scripts/Harness/Editor/EditorCheck.ModWindows.cs`. The drop-down then lists Kerbin and Mun, picks Mun, closes, and the title changes to "Slope Map of Mun". The run passed (`exit 0`).

**Open question.** Plan 1684's passing run listed `Moho, Kerbin`, so Moho had data then. Its source is not identified; this plan does not explain it.

## Problem (b): the dark rectangle in the zoom map

**Not fixed.** Reproduced in a flight (`-harness scansat-flight`, 100 km orbit, zoom toggle at 10 s, picture at 60 s, `scansat-flight-zoom.png`): an opaque near-black rectangle at the centre of the zoom map, around the vessel marker. At 60 s the map area is still a flat grey and the main map shows "Map Database Generating 0.1%", so the rectangle is in a region the build had not filled. Its cause is not isolated; SCANsat's spot-map fill was not traced.

## Changes

| File | Change | Why |
|---|---|---|
| `modhost/Stubs/Assembly-CSharp/World.cs` | 1811's hunk: a scaled-space material gets a named stand-in shader (`Periapsis/Scaled Body`) | Without it SCANsat's big map constructor threw (`GetVisualMapTexturesForBody`, `material.shader.name`), the log held "Something Went Wrong Initializing UI Objects" lines, and the zoom map was never made. |
| `modhost/Runtime/ScaledSpaceTextures.cs` | 1811's hunk: colour-map cache keyed by the install's data folder too | Same as 1811. |
| `godot/Scripts/Harness/Editor/EditorCheck.ModWindows.cs` | `VisitScansatBody("Mun")` in `AddScansatWindowsScript`; helper | Gives the drop-down a second body (see (a)). |
| `godot/Scripts/Harness/Flight/ScansatFlightCheck.cs` | Zoom toggle (toolbar index 2) at 10 s; zoom picture `scansat-flight-zoom.png` at 60 s; engineer picture moved to 64 s | Needed to look at the zoom map for (b). |

## Verification

- `editor-part-mods -mods-scansat-windows` (`PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=SCANsat`, the 51-mod `-mods` list, `-install KSP-modtest`, `--max-fps 30`, fresh `-saves`): **exit 0**; the drop-down choices are Kerbin and Mun, picked Mun, closed after the choice, title changed to Mun.
- Before the change, the same run failed both Celestial Body checks (out1) and logged 2 SCANsat "Something Went Wrong" NREs; with the shader hunk alone (out2) the NREs were gone and the list was still Kerbin-only.
- `scansat-flight` with the zoom step: the zoom picture was taken (`scansat-flight-zoom.png`); the rectangle is visible (see (b)).
- Quick tier: see the hand-back.
- Build warnings: see the hand-back.

## Future enhancements

1. Find what fills the zoom map's centre region and why it stays opaque near-black (SCANsat's spot-map fill, `SCANmap.getPartialMap`).
2. Find what gave Moho SCANsat data in plan 1684's run.
