# 270-godot-manoeuvres.md — Manoeuvre nodes in the Godot head (Godot step 5, part B)

**Status:** IMPLEMENTED, not committed (2026-10-15). Shared rules, Unity repointed, Godot nodes/panel/burn bar, harness `manoeuvre` passes, Unity parity run. Review pending.

## Goal

In the Godot map the player places a manoeuvre node by clicking the orbit line, edits its prograde/normal/radial Δv with
the Δv panel (drag handles and clicks), retimes it by dragging along the orbit, steps between nodes, deletes it, sees the
planned orbit (ghost line and its patches), the burn marker on the navball and the burn bar (time to node, burn time), and
executes the burn. A node placed and burned in Godot ends in the same orbit as in Unity. Closes roadmap step 5.

## Problem

- Unity: `ManoeuvreNodeInteraction.cs` (794 lines: placement by closest point on a drawn segment, marker pick, retime drag,
  context menu with delete/execute), `ManoeuvreDeltaVPanel.cs` (649: six handles, drag integration `IntegrateDrag` — Δv rate
  from drag distance — click steps, readouts, prev/next/delete), `Tools/ManoeuvreTool.cs` (231), ghost lines and node markers in
  `OrbitLineRenderer` (`UpdatePrimaryGhostLine`, `UpdateChainedGhostLines`, `UpdateNodeMarkersAndArrows`), burn bar in
  `FlightHud` (`BuildBurnBar`/`UpdateBurnBar`).
- The plan itself is sim state (`sim/Vessel/ManoeuvreNode.cs`, `ManoeuvrePlan.cs`); the navball manoeuvre marker comes from
  `NavReference` (plan 266). Rules still in Unity: the closest-UT-on-path search (geometry on sampled path points), the drag-
  to-Δv-rate law and click step sizes, ghost/chained segment construction and plan-hash invalidation, burn-time estimate and
  burn-bar text, node marker/burn-arrow positions.

## Solution

- **Shared, `sim/Presentation`:** `ManoeuvreEditing` — closest UT on a sampled path to a ray/point given in the path's frame
  (pure geometry on `ForwardOrbitPath` points), retime clamping, drag-to-rate law and click steps, prev/next selection;
  `OrbitLines` (plan 269) gains the planned-orbit lines (ghost and chained patches) and node marker positions with the plan-
  hash cache rule moved from Unity; `BurnInfo` — time to node, estimated burn duration (from current thrust and mass, the
  rule Unity uses), burn-bar text via `HudText`. Unity calls all of it; behaviour unchanged.
- **Godot:** node placement and retime in `MapView` (mouse ray → map frame → `ManoeuvreEditing`), node marker and burn arrow
  nodes, ghost lines via `OrbitLineNodes`, `ManoeuvrePanel` (kit: three axis rows with ± drag handles and readouts, prev/next/
  delete, total Δv), context menu (delete, execute/warp-to), burn bar in the HUD, manoeuvre hold mode on the navball (plan 266
  hold buttons already include it if Unity's do). Tool rail's Manoeuvre button enabled (plan 267 left it disabled).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/ManoeuvreEditing.cs`, `BurnInfo.cs`, `OrbitLines.cs`, `HudText.cs` | New/Modify | Shared rules |
| `unity/.../ManoeuvreNodeInteraction.cs`, `ManoeuvreDeltaVPanel.cs`, `OrbitLineRenderer.cs`, `FlightHud.cs`, `Tools/ManoeuvreTool.cs` | Modify | Call rules |
| `godot/Scripts/Map/*`, `godot/Scripts/Ui/ManoeuvrePanel.cs`, `BurnBar.cs`, `ToolRail.cs`, `Hud.cs`, `Harness.cs` | New/Modify | Views |
| `tests/…` | New | Rules |

## Implementation Order

1. Shared rules + tests; Unity repointed; offline compile.
2. Godot placement, retime, markers, ghost lines.
3. Panel, context menu, burn bar, tool rail entry.
4. Harness `manoeuvre` and the Unity parity run; docs; roadmap step 5 closed.

## Verification

- **Unit:** closest UT on a sampled circular path for a point at a known true anomaly equals that UT (± one sample interval,
  then refined); drag law values by hand; burn duration for a known thrust, mass, Isp and Δv by the rocket equation by hand;
  ghost line after a +100 m/s prograde node at periapsis of a circular orbit has apoapsis matching the vis-viva hand value.
- **Godot harness `manoeuvre`:** in a 100 km circular orbit place a node by a synthetic click on the line at a known point;
  set +500 m/s prograde through the panel (drag and clicks); the ghost line's apoapsis (read back from vertices) matches the
  sim's planned orbit (0.1 %); hold manoeuvre and burn with player inputs to the node's end; final orbit elements recorded.
- **Parity (step 5 "done when"):** the same node (UT, Δv) burned the same way in Unity via `PeriapsisHarness` (add a method if
  needed) — final apoapsis/periapsis agree within 1 % (state both); if Unity can't be driven, say so.
- **Regression:** `dotnet test`; Unity offline compile; Godot `map`, `navball`, `launch` unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Burn execution differences (manual burn) | Medium | Same scripted input law in both heads; compare final orbit with a tolerance |
| Picking on thin lines | Medium | Screen-space distance threshold as Unity |
| Panel input fighting the map camera drag | Medium | Kit panels stop mouse |

## Future Enhancements

1. Target selection and closest-approach markers (part of step 9's vessel/docking work).

## Outcome

Built and measured 2026-10-15. `dotnet test Periapsis.sln`: Data 925 passed, Sim 2577 passed (14 new in `ManoeuvreEditing270Tests`; plan 269 left 2563). Plugins synced after the last `sim/` edit. Unity offline compile (C# 9, real Unity DLLs, csproj in temp) 0 errors (78 warnings, all pre-existing kinds: obsolete `FindObjectOfType` in the harness etc.; not compared against a prior count). Godot build `--no-incremental`: 24 warnings, all in sim/data, none in a godot file.

**Shared rules moved.** `sim/Presentation/ManoeuvreEditing` (closest time on a sampled path to a ray by the angle at the ray origin with the time interpolated along the edge, retime clamp, the drag rate law, click steps, selection walk, panel texts), `BurnInfo` + `BurnBarModel` (burn timing, rocket-equation time, the burn bar's bands, the held split during a burn, lines and cues), `HudText.FormatSpan`, and in `OrbitLines` the plan hash, the ghost cache rule, node position on a path, planned-orbit lines (`GhostCurrent/Patch/Transfer`), `NodeMarkers` (position, burn direction) and `PickPaths`. Unity `ManoeuvreNodeInteraction` (picking), `ManoeuvreDeltaVPanel` (drag, click, texts), `OrbitLineRenderer` (hash, cache validity, node position; the async task stays), `FlightHud` (`UpdateBurnBar` now draws a `BurnBarModel`) and `ManoeuvreTool` call them. **Not unchanged in one way:** Unity's old `ClosestPointOnLineSegmentToRay` projected the ray origin (the camera) onto each edge, which is not the point under the pointer; picking now uses the true ray-to-edge closest point. Not exercised in the Unity Editor by clicking (no mouse driving): only compiled, and the burn below ran through the same session API.

**Godot unit tests (hand values).** Closest UT on a 360-sample circle of 700 km / 6000 s for a ray through the point at 1 rad: 954.93 s by hand, within one sample interval and within 0.5 s refined, segment 57; edges behind the ray or between attractors skipped; drag rate 150 px -> 600, -75 -> -225, advance by sign; clicks 5 / 100 / 0.5; selection wraps; burn time 60 kN, 10 t, Isp 320 s, 500 m/s = 77.0335 s; burn bar bands 0.6 / 0.3 / 0.1 and lines for node 500, stage 300, craft 450; held split while burning; ghost line after +100 m/s at 1000 s on a circular 700 km orbit: apoapsis 840,194.3 m (vis-viva) within 1e-3, periapsis within 1e-3, marker on the old orbit, burn direction unit and perpendicular to the radius; cache: 1 rebuild, none at 0.1 s, one at 0.3 s, none inside the 0.2 s throttle after an edit, one after.

**Godot harness `manoeuvre`** (`-site orbit`, Kerbal X, 1600x900, 10,561 frames, mean 5.7 ms; outputs `scratchpad/man2`; screenshots viewed: `manoeuvre-node.png`, `-ghost.png`, `-menu.png`, `-hold.png`, `-final.png`). Orbit 700,000 m, period 1958.13 s. Hover preview dot 0.046 px from the projected point; click placed the node at T/4 with a 0.0001 s time error and the dot 6e-5 px off; drag retime to T/2 error 2.5e-6 s; the cancel put it back exactly. Handle pull 120 px for 50 frames: +360.0 m/s (hand 360), 9 clicks to +500 (readout 500.0). Drawn planned apoapsis radius 2,070,712.7 m vs the sim's post-burn orbit 2,070,965.3 m (1.2e-4, limit 1e-3) and vis-viva 2,070,965.3; periapsis 2.8e-8; burn arrow drawn. Second node on the planned orbit at +0.07 s from the expected time; Next/Previous titles right; right click opened the menu, Delete left one node. Burn bar countdown "T-15:16.9 (21.3s)" vs node time less half the burn 916.87 s (shown 916.9). Burn flown with player inputs: assist, Manoeuvre hold, Space (stage 7), marker centred after 46 s (0.71 px), warped up to 50x, Z at the bar's zero, Ctrl below 60 m/s, X when the node was gone: 36.9 s burn (the estimate said 21.3 s: the estimate is the session's, unchanged), node flown. Planned Ap/Pe altitude 1,470,965.3 / 99,999.99 m; final **1,466,264.5 / 99,999.5 m** (Ap 0.23 % under plan, limit 1 %). Node UT 12,680.7673 (979.064 s after the start at UT 11,701.703), +500 m/s prograde.

**Parity with Unity** (Editor over MCP, play mode, Kerbal X from the pad placed in a 100 km circular orbit with `PlaceInCircularOrbit`, new `PeriapsisHarness.ParityManoeuvreBurn(979.064, 500)`: same node time offset and Δv, same law: Manoeuvre hold, stage, aligned within 1 deg for 1 s, warp ladder, full throttle at countdown 0, throttle down below 60 m/s, cut when the node is gone, stepping the session at 1/60 s): planned Ap/Pe 1,470,965.2 / 99,999.6 m, final **1,466,264.4 / 99,999.2 m**, burn 35.9 s. Godot 1,466,264.5 / 99,999.5: Ap differs by 0.1 m, Pe 0.3 m (limit 1 %). Caveat: the Unity run is a scripted session loop, not keystrokes; the two heads share the sim, so this compares the head-side rules and the sim, not two physics engines.

**Regression.** Godot `map` passes, altitude 99,155.0732 m, vertical 16.9933 m/s, stage 7, 73 parts, as before; `navball` altitude 100,000 m, stage 7, 73 parts, as before (its `failed` flag false); `launch` altitude 3895.4942 m, vertical 264.8431 m/s, stage 6, 70 parts, identical to the baseline; `resources` passes with the rail now expecting Manoeuvre enabled. Frame mean (machine load varies): map 22.3 -> 28.6 ms, navball 9.3 -> 14.3, launch 7.2 -> 8.5 (not investigated; the map change adds a plan and pick-path pass, an empty plan costs one reset).

**Not done / not checked.** Unity Editor interaction by mouse (picking, handle drag, menu, burn bar visuals) after the refactor: compile-checked only. Real OS mouse and keyboard in Godot (events are pushed into the viewport). A plan with a patch or transfer arc (SOI-crossing ghost lines) was not looked at in Godot; chained multi-node ghost segments only with two nodes, briefly. Other UI scale or accent. Placing a node in the Godot flight view (no orbit lines there). Warp-to-node: Unity has none. The frame-time rise above is unexplained.
