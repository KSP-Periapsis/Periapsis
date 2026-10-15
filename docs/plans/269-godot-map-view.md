# 269-godot-map-view.md — Map view and orbit lines in the Godot head (Godot step 5, part A)

**Status:** IMPLEMENTED, not committed (2026-10-15). Shared `OrbitLines` / `MapCameraRules`, Unity repointed, Godot map built; harness `map` passes. Review pending.

## Goal

Press M in the Godot head and see the map: the focused body and the system, every body's orbit, the vessel's orbit with
its patched-conic continuation across sphere-of-influence changes, apoapsis/periapsis markers with altitude labels, and a
camera that orbits, zooms and refocuses (Tab / click) like Unity's. The line geometry comes from one shared sampler, so the
drawn orbit is the sim's orbit. Manoeuvre nodes, their editing and the Δv panel are part B (plan 270). Roadmap step 5.

## Problem

- Unity: `OrbitLineRenderer.cs` (2026 lines) mixes rules with drawing — which orbits to draw at which LOD tier
  (`BodyRenderer.ComputeTier`), cache validity (`ElementsNearlyEqual`, `PathStillValid`, `GetOrRebuild*`), sample generation
  (`TryBuildSamples`, `ForwardOrbitPath` use, inertial conversion of patched segments, `StartIndex`/`FindSampleIndexAtUt`),
  Ap/Pe positions and labels (`UpdateApPeMarkers`), and when the vessel orbit is hidden near the craft.
- `SolarSystemCamera.cs` (1019 lines): map toggle, saved/restored zoom (`CloseUpFactor.MapOrbitMetres`), focus cycling,
  zoom clamps, all in sim metres, mixed with Unity camera code.
- `sim/Orbit/ForwardOrbitPath.cs` already does the patched-conic prediction.
- The Godot head has no map view.

## Solution

- **`sim/Presentation/OrbitLines`.** A sampler that, for a world, UT, camera focus and LOD tier, returns the lines to draw as
  polylines of points in inertial metres relative to a stated origin (each line: kind — body/vessel/patch/escape, owning id,
  attractor id, points, whether closed), plus Ap/Pe markers (position, altitude above the attractor's surface, label text via
  `HudText`). It owns the cache validity rules and the LOD choice moved from Unity. Unity's renderer consumes it and keeps
  `LineRenderer` upload, widths and colours. Behaviour unchanged.
- **`sim/Presentation/MapCameraRules`.** Map toggle zoom save/restore, zoom clamps per focus, focus cycle order. Unity's camera
  calls it.
- **Godot `MapView`.** A separate map scene layer with its own camera: positions scaled by a map factor so the solar system fits
  the depth range (state the factor rule; the double-precision engine still benefits from a scale for depth), bodies drawn
  as spheres at scale with their colour maps, lines as `ImmediateMesh` line strips with screen-constant width (shader or
  per-frame thickness), Ap/Pe markers as kit labels. Camera orbits the focus (drag), zooms (wheel, clamped by
  `MapCameraRules`), Tab cycles focus, M toggles. Flight HUD hides map-irrelevant panels as Unity does. Colours in `UiTheme`.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/OrbitLines.cs`, `MapCameraRules.cs` | New | Shared sampling and camera rules |
| `unity/.../OrbitLineRenderer.cs`, `SolarSystemCamera.cs` | Modify | Consume shared code |
| `godot/Scripts/Map/MapView.cs`, `MapCamera.cs`, `OrbitLineNodes.cs`, `MapMarkers.cs` | New | Map head |
| `godot/Scripts/FlightInput.cs`, `Hud.cs`, `Boot.cs`, `Harness.cs`, `Ui/UiTheme.cs` | Modify | Toggle, HUD, scenarios |
| `tests/…` | New | Sampler and camera rules |

## Implementation Order

1. `OrbitLines` + tests; Unity repointed; offline compile.
2. `MapCameraRules` + tests; Unity repointed.
3. Godot map scene, camera, lines, markers.
4. Harness, docs.

## Verification

- **Unit (independent values):** a circular 100 km orbit samples to points all at r = R + 100 km (±1 m); an elliptic orbit's
  furthest/nearest sample radii equal a(1±e) within sampling error, and the Ap/Pe markers sit exactly at those; a trajectory
  that leaves the home SOI produces a patch whose first point coincides with the SOI crossing given by `ForwardOrbitPath`.
- **Godot harness `map`:** in a known orbit, read back the drawn vessel line's vertices, convert out of map scale, and report
  apoapsis/periapsis radii vs the sim's elements (within 0.1 % — the step-5 "done when"); a Mun-transfer craft (spawn with a
  trajectory leaving the SOI; add a harness spawn if needed) shows a patch line; Tab cycles focus to the moon; screenshots of
  the home orbit and the transfer, viewed.
- **Regression:** `dotnet test`; Unity offline compile; Unity map unchanged (MCP: vessel line point count and Ap/Pe marker
  positions before/after in map view); Godot flight scenarios unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Cache rules moved wrong → stale or flickering lines | Medium | Same tests Unity relied on; before/after point counts |
| Line width in Godot (no native thick lines) | Low | Screen-space quad strip or shader; looks need not match |
| Map scale vs sim precision | Low | Scale only at the last step, from double inertial points |

## Future Enhancements

1. Plan 270: manoeuvre nodes, editing, Δv panel, burn parity.

## Outcome

Built and measured 2026-10-15. `dotnet test Periapsis.sln`: Data 925 passed, Sim 2563 passed (11 new in `OrbitLines269Tests`; plan 268 left 2552). Plugins synced (twice, the second after the last `sim/` edit); Unity offline compile (C# 9, real Unity DLLs, csproj in temp) 0 errors, 1 warning. Godot build `--no-incremental`: 24 unique warnings, all in sim/data, none in a godot file.

**Shared rules moved.** `sim/Presentation/OrbitLines` (LOD tier, which body orbits are drawn at which tier, when the vessel path is hidden, body-orbit and vessel-path sampling, the element-tolerance cache and 50 ms rebuild throttle, Ap/Pe positions and labels, and `Sample` for whole polylines) and `MapCameraRules` (zoom limits, entry/exit distances, wheel notch, focus slot order). Unity `OrbitLineRenderer` lost its cache classes, `TryBuildSamples`, `PathStillValid`, the visibility branches and the Ap/Pe maths (about 440 lines), `BodyRenderer.ComputeTier` and `SolarSystemCamera` call the rules; drawing, widths and colours stay. Not moved: the manoeuvre ghost lines and node markers (plan 270).

**Unity before/after** (Editor over MCP, play mode, Kerbal X placed on a circular 150 km orbit, map view, new `PeriapsisHarness.DescribeMapOrbit`): before and after (twice) the same: factor 1e-6, lines `OrbitLine_6`, `_7` (moon orbits) and `_0` (vessel) at 2049 points each, Ap-Pe distance 1,499,999.6 m before and 1,499,999.5 m after (= 2 x 750 km; 0.1 m is float rounding of the display position). Positive check: the harness method that only exists in the new assembly ran.

**Godot unit tests (independent values).** Circular 100 km orbit: 2048 points all within 1 m of R + 100 km (body centre offset and origin shift included). Ellipse rp 700 km / ra 2400 km: extreme sample radii within 1e-4 of a(1 +- e), markers within 1 mm, altitudes and label texts "Pe 100.0 km" / "Ap 1,800.0 km". SOI: a transfer through the child's sphere of influence gives a patch whose first point is the last point of the walk to under 1 m and 5e6 m +- 5e4 from the child; with a moving child the patch is anchored where the child is at the crossing, not where it is now. Tier thresholds, visibility table, close-camera hide, cache hit under 1e-12 noise, throttle inside 50 ms, rebuild after, landed vessel draws nothing, hyperbolic orbit has a periapsis marker only, all `MapCameraRules` values by hand.

**Godot harness `map`** (`-site orbit`, 1600x900; outputs in `<scratchpad>/map2`; screenshots viewed). Ellipse Pe 720,000 m / Ap 1,400,000 m radius (120 / 800 km up): drawn from 2048 uploaded line vertices, apoapsis 1,399,999.938 m (relative error 4.4e-8) and periapsis 720,000.135 m (1.9e-7), limit 1e-3; markers at 720,000 and 1,400,000 m exactly, labels "Pe 120.0 km" / "Ap 800.0 km" equal to the hand text; ribbon width 2.5 px of 2.5. Wheel notch 0.88; drag yaw/pitch by 0.005 rad per pixel. Transfer: the sim's walk reaches the moon (Mun, SOI 2,429,559 m) 19,940 s ahead; the patch line is drawn (381 points) about the moon, starts 0.477 m from the end of the vessel line and 2,429,575 m (SOI + 16 m) from where the moon is at the crossing, no point farther out. Tab from the vessel: no focus, Sun, Moho, Eve, Gilly, Kerbin, Mun after 1 to 7 presses (the expected list written out from the body order), origin 0 m from the moon; double clicks focus the vessel and the moon; M returns with the flight camera current. `map-home.png`, `map-transfer.png`, `map-moon.png`, `map-patch.png`. Frame mean 19.1 ms over 279 frames at 1600x900 including shots and the ribbon rebuilds (p95 55.5 ms; not profiled further).
- Flight scenarios unchanged: `launch` altitude 3895.4942 m, vertical 264.8431 m/s, stage 6, 70 parts, as before; `navball` (orbit) both holds pass, marker offsets 0.225 and 0.309 px, as before. Frame mean `launch` 9.6 ms before, 6.1 ms after; `navball` 14.0 before, 8.6 after (machine load differs run to run).

**Differences from Unity, on purpose** (also in `godot/README.md`): the patch segment is drawn about the next body where it will be at the crossing (Unity draws it about the body's present position, which leaves a gap on a moving body: a bug in Unity, left as is); focusing a body in the map frames it between 2.5 and 40 radii; the hyperbolic periapsis marker (Unity's marker code throws for e >= 1, now fixed through the shared code).

**Not done / not checked.** Manoeuvre nodes, ghost lines, the delta-v panel, clicking an orbit (plan 270). The map scale of 1e-6 and depth range only exercised out to the home system plus the star (the far planets are in view only at System tier, looked at in no screenshot). Unity map: no screenshot compared, only the line counts and Ap-Pe distance above, no map camera interaction (Tab, wheel, M back and forth) driven after the refactor. Real OS mouse and keyboard (the harness pushes events into the viewport). Another UI scale or accent. Moon orbit lines at the Soi tier in Godot were not looked at (the transfer shot is at System tier). The mesh's culling margin is a fixed 1e7 units. Windows only.

