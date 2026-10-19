# 385 - Plume widths and gimbal, smooth node drag, per-stage burn bands, map End focus

**Status:** DONE (2026-10-19). Godot head and shared `sim/` / `data/` (Unity frozen, ADR-017). Branch `385-plumes-drag-burn`. Builds on plans 322 and 377 (plume width from the bell), 321 (burn bar and timer arc), 331 (planned-orbit cadence), 345 (graphics presets) and 375 (End is `camera.focus_primary_craft`).

## Problem (owner)

1. The Swivel's plume is far too wide and the Reliant's slightly too wide.
2. The plumes do not follow the gimbal: the nozzles swing, the plume stays on the unmoved direction.
3. Dragging a manoeuvre node is choppy.
4. A multi-stage burn: the burn bar and the navball timer arc should show each stage's share in its own colour, each stage's burn time from that stage's own thrust, Isp and mass, recomputed on staging mid-burn.
5. End (`camera.focus_primary_craft`) does nothing in the map.

## Findings

1. **Plume width.** `ExhaustRules.TryMeasureBellExit` took the widest vertex anywhere below the thrust transform as the bell exit. On a part whose thrust transform sits high in the model that is the engine's own mounting flange: the Swivel (`liquidEngine2`) profile below its thrust transform is 0.47 m at 0.1 m down and 0.32 m at the lip (0.585 m down); the Reliant 0.47 m against a lip of 0.415 m. Plan 377 found the same fault for the aerospike (a ring, handled apart). The census now prints the model's profile below each thrust transform in ten slices of its depth (`ExhaustRules.BellProfile`).
2. **Gimbal.** `PlumeNodes.Apply` placed the plume along the part's fixed model -Y from the thrust transform's position. The gimbal turns a node that the thrust transform hangs under (every one of the 44 nozzles of the 34 gimbal engines in the catalogue is that node or below it), so the exit followed the nozzle and the direction did not. Of 44 nozzles, 36 swing more than half a degree at a 0.1 rad command; before this plan every plume stayed at 0.00 degrees.
3. **Node drag.** The planned orbit is rebuilt at most every 200 ms at full quality (200 samples a segment, 10 to 15 ms a rebuild in the harness), so a drag showed a hitch every fifth frame, a planned orbit that updated five times a second, and (for a node whose burn changes the orbit) a handle that sat at the old planned orbit's sample until the next rebuild.
4. **Burn bands.** The three bands of plan 270 (active, later, shortfall) were removed from the Godot HUD in plan 321 and never split by stage. The burn duration was already stage-aware (`FlightStageAnalysis.BurnDurationSeconds`: each row has its own mass at ignition, mass flow and exhaust velocity from the walk), but only the total reached the HUD.
5. **End.** `FlightInput` applies `FocusPrimary` to the flight camera's focus; the map and the tracking station have their own focus and nothing read the key there (`MapView` handled only `camera.toggle_map` and `camera.cycle_focus`).

## Solution

1. **Bell rim.** The exit radius is the widest reach of the vertices in the last tenth of the depth of the deepest vertex (at least 2 cm, at most 10 cm): the rim. The offset is the deepest vertex as before; the 40 percent rule, the 2 x radius reach filter, the neighbour cap and the aerospike path are unchanged. `PERIAPSIS_BELL_WIDEST=1` draws the old rule for before pictures.
2. **Plume on the gimbal.** `PlumeNodes.Capture` finds the model node the part's gimbal turns (`gimbalTransformName`) and whether the thrust transform hangs under it, and keeps the pose node's orientation at rest in the model root's frame. `Apply` turns the part's -Y by how far that node has turned from rest (in the clone's frame, so the part's own place drops out) and starts the exit from the thrust transform along that direction. A nozzle the pose does not move keeps its plume. `PERIAPSIS_PLUME_FIXED_AXIS=1` draws the old plume.
3. **Adaptive drag cadence.** `OrbitLineQuery.DragBudgetMs` (more than 0 while a node is dragged; the editor's `Retiming`). In `OrbitLines.RefreshGhost` a drag rebuilds as often as the measured rebuild cost allows: `MinRebuildIntervalSeconds(cost, budget, frame)` is `(ceil(cost / budget) - 0.5)` frames (zero when the cost fits), from a smoothed measurement of the last rebuild. The drag preview samples 48 points a segment instead of 200; the release (a query with no budget) rebuilds once at full quality at once, lifting the old throttle. The budget is the preset's: `GraphicsQualityRules.NodeDragBudgetMs` Low 2, Medium 3, High 5 ms (never chosen: High), set on `MapView.NodeDragBudgetMs` with the other preset levels. While the planned orbit lags the plan the node's marker is placed on the path the node starts from (which a drag does not change) at the node's own time, so the handle follows the pointer every frame whatever the rebuild did. An interplanetary chain, which costs many times the budget, updates every few frames by the same rule. `PERIAPSIS_NODE_DRAG_OLD=1` gives the old cadence and marker for before numbers.
4. **Per-stage bands.** `FlightStageAnalysis.BurnStageShares(analysis, dv, out shortfall)` splits a burn over the stage rows in firing order (stage Δv, and `t = (m0 / mdot)(1 - exp(-dv / ve))` from that row's own mass, flow and exhaust velocity); `BurnDurationSeconds` is its sum. The HUD snapshot carries the shares and the shortfall for the Δv still to fly, from the cached analysis, which the session recomputes on staging, on a part count or activation change and while burning, so staging mid-burn re-splits the remainder. `BurnBarModel.Bands` turns them into fractions of the burn's full Δv (the node's, or the burn's original while it is under way, so the bar shrinks) and each band keeps its stage number, so a stage keeps its colour when earlier stages drop. The burn readout draws a stacked strip under its lines and the navball's timer arc splits its fill into the same colours (`UiTheme.BurnStageColour`, a six-colour palette by stage number, the shortfall in the danger colour).
5. **End in the map.** `MapView` focuses the active craft on the `camera.focus_primary_craft` binding while it is shown; the tracking station's controller returns to the selected vessel (or the controlled one when a body has the focus) on the same binding (`TrackingStationController.RefocusVessel`).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/ExhaustRules.cs` | Modify | Bell rim rule, `BellProfile`, old rule kept for the before pictures |
| `godot/Scripts/PlumeNodes.cs` | Modify | Gimbal pose node and rest, exhaust direction from the nozzle's turn, bell profile on the plume |
| `godot/Scripts/PartPoseNodes.cs` | Unchanged | (see known-bugs: only the first nozzle of a multi-nozzle engine is posed) |
| `sim/Presentation/OrbitLines.cs` | Modify | Drag budget, cheap preview, adaptive interval, full rebuild on release, node marker from the pre-burn path |
| `data/Settings/GraphicsQualityRules.cs` | Modify | `NodeDragBudgetMs` per preset |
| `sim/Craft/FlightStageAnalysis.cs`, `sim/Presentation/FlightHudSnapshot.cs`, `DemoFreePlaySession.cs`, `BurnInfo.cs` | Modify | `BurnStageShares`, snapshot fields, `BurnBand`, `BurnBarModel.Bands` |
| `godot/Scripts/Ui/BurnBar.cs`, `NavballView.cs`, `UiTheme.cs`, `Hud.cs` | Modify | Stacked strip and split arc in stage colours |
| `godot/Scripts/Map/MapView.cs`, `Tracking/TrackingStationController.cs`, `Hub/Boot.Hub.cs` | Modify | End refocus; drag budget wiring |
| `godot/Scripts/Map/ManoeuvreEditor.cs`, `ManoeuvreCheck.cs`, `PlumeCensus.cs`, `EffectsCheck.cs`, `VesselNodes.cs` | Modify | Harness: drag sweep, bell and gimbal census, galleries |
| `tests/Periapsis.Sim.Tests/Plan385Tests.cs` | New | Rules (rim, shares, bands, cadence, drag fixture) |
| `docs/plans/385-*.md`, `docs/plans/known-bugs.md`, `docs/00-project-plan.md`, `godot/README.md` | New, Modify | Plan, task, standing plan |

## Verification

Run in a worktree with `PERIAPSIS_KSP_INSTALL` set; pictures are in each run's `-out` folder (not committed: they hold game content).

**1. Plume width** (`-harness plumes -craft Kerbal X`, `PERIAPSIS_PLUME_CENSUS_ONLY=1` to skip the ascent; `engineRows` and `variantRows` of the report). Bell exit and drawn plume radius at the nozzle (metres; liquid and solid styles draw at the bell, so the two columns are one number), every engine that draws a flame, before to after; unchanged engines are not repeated below:

| Engine part | Bell exit before | after |
|---|---|---|
| `liquidEngine2` (Swivel) | 0.473 | **0.319** |
| `liquidEngine2_v2` (Swivel, new model; Shroud, TrussMount, Bare variants alike) | 0.341 | 0.323 |
| `liquidEngine` (Reliant) | 0.473 | **0.415** |
| `liquidEngine_v2` (Reliant, new model; Shroud, TrussMount, Bare alike) | 0.496 | **0.389** |
| `liquidEngineMini` (Spark) | 0.160 | 0.117 |
| `ionEngine` | 0.229 | 0.199 |
| `omsEngine` | 0.112 | 0.103 |
| `smallRadialEngine` | 0.098 | 0.095 |

Unchanged (rim and widest vertex agree, or no bell in the model so the thrust radius stands): `LiquidEngineKE-1` 0.779, `LV-T91` 0.237, `LV-TX87` 0.300, `RE-I2` 0.367, `RE-J10` 0.802, `RK-7` 0.171, `RV-1` 0.120, `Pollux` 0.765, `Size1p5_Tank_05` 0.112, `smallRadialEngine_v2` 0.085, `liquidEngineMini_v2` 0.095, `toroidalAerospike` 0.594 (ring), `radialEngineMini(_v2)` 0.05 / 0.06, `microEngine(_v2)` 0.05 / 0.06, `liquidEngine3` (Terrier) 0.323, `liquidEngine3_v2` 0.374, `nuclearEngine` 0.422, `liquidEngine1-2` (Mainsail) 0.809, `liquidEngineMainsail_v2` 1.109, `radialLiquidEngine1-2` 0.212, `liquidEngine2-2` (Poodle) 0.377, `liquidEngine2-2_v2` 0.500, `engineLargeSkipper` 0.598, `engineLargeSkipper_v2` 0.625, `SSME` 0.671, `Size2LFB(_v2)` 0.671, `Size3AdvancedEngine` 0.949, `Size3EngineCluster` 0.671, `MassiveBooster` 0.549, `RAPIER` bell 0.218 (plume 0.174 by the neighbour cap), the solid boosters (`solidBooster` 0.571, `_v2` 0.452, `_sm` 0.294, `_sm_v2` 0.452, `solidBooster1-1` 0.615, `Thoroughbred` 0.875, `Clydesdale` 1.250, `Shrimp` 0.313, `Mite` 0.313, `sepMotor1` 0.090, `LaunchEscapeSystem` 0.031). The Swivel's plume was 48 percent wider than its bell and is now equal; the Reliant's was 14 percent (v2: 28 percent). Pictures (`PERIAPSIS_PLUME_GALLERY=bells`, `effects-bell-<engine>.png`; `PERIAPSIS_BELL_WIDEST=1` for before): the plume's base meets the lip.

**2. Gimbal** (same census, `gimbalRows`): every engine with a gimbal is built with its poses and commanded 0.1 rad pitch and yaw; the thrust transform's world rotation between rest and deflected is the oracle. Before (`PERIAPSIS_PLUME_FIXED_AXIS=1`): 36 of 44 nozzles turned 1.4 to 8.1 degrees and every plume stayed at 0.00 degrees (the census fails with 40+ lines). After: 44 of 44 nozzles, exhaust within 0.00 degrees of the nozzle's own turn, exit on the thrust transform's line, `fails` empty for the census. Pictures (`PERIAPSIS_PLUME_GALLERY=gimbal`, camera along the turn axis, `effects-gimbal-<swivel|ssme|thud>.png`): the plume leans with the bell. The 8 nozzles that do not move are the second to fourth nozzles of twin and quad engines (RAPIER, Twin-boar, Mammoth): `PartPoseNodes` poses the first node of the gimbal's name only (known-bugs), and their plumes stay with their bells.

**3. Node drag** (`-harness manoeuvre -site orbit`, a 90-frame drag of a node with a 150 m/s burn through 0.35 of an orbit, `PERIAPSIS_HUD=off PERIAPSIS_NODE_DRAG_ONLY=1`; `nodeDragSweep` in the report; the old cadence with `PERIAPSIS_NODE_DRAG_OLD=1`; a real run on a busy GPU):

| | old | new |
|---|---|---|
| planned-orbit rebuilds in the 90 frames | 14 | 83 |
| rebuild cost (smoothed) | 10 to 15 ms at 200 samples | 2 to 3 ms at 48 samples (budget 3 ms) |
| map update, 95th percentile / worst | 14.6 / 18.8 ms (up to 24.9 / 42.6 on other runs) | 13.1 / 16.8 ms |
| node dot against the pointer, mean / worst | 0.6 to 6.1 / 167 px (stale plan) | 0.01 / 0.01 px |
| samples after the release | 200 | 200 (full-quality rebuild at once) |

The harness's own earlier drag steps and the `> STAGE` countdown line fail on this machine with the HUD up, on the old and the new cadence alike (the pushed pointer events over the manoeuvre panel and the navball never reach the map; a defect of the check, not of the editor); the sweep avoids it with the HUD off. `Plan385Tests` hold the rule: a fit rebuilds every frame, a tiny budget holds the rebuild and the marker still follows, the release rebuilds in full, ten times the budget is every tenth frame.

**4. Burn bands** (`Plan385Tests`: a two-stage analysis, 1000 m/s at 10 t, 50 kg/s, 3000 m/s and 800 m/s at 4 t, 20 kg/s, 3500 m/s; burn 1500 m/s: 1000 m/s in 56.694 s and 500 m/s in 26.624 s, total 83.318 s by hand; staging mid-burn drops the first row and the remainder is the second stage's 26.624 s; a 2000 m/s node leaves 200 m/s shortfall). Harness (`manoeuvre`, Kerbal X, a 500 m/s node): stage 7's 302 m/s and stage 6's 198 m/s as a green and a blue band in the strip and on the arc before the burn, and, 297 m/s from the end, a 99 m/s green and a 198 m/s blue band (0.2 and 0.4 of the original) with the arc at 0.59 (`manoeuvre-arc-filling.png`, `manoeuvre-arc-burning.png`).

**5. End.** `manoeuvre` (`endKey` in the report): with the map shown and the home body focused (`FocusBody`, as after a double click on a body), a pushed End key leaves the camera on the primary vessel with no body focus (`craftFocusedAfterEnd` true). The tracking station's path is the same binding on its own controller and is not exercised by a scenario.

Tests: `dotnet test Periapsis.sln` once at the end with `PERIAPSIS_KSP_INSTALL` set.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The rim window (a tenth of the depth, 2 to 10 cm) reads a part with geometry deeper than its bell (a leg, a skirt below the nozzle) as the bell | Low | Census of every stock engine above; the profile is in the report for any engine that looks wrong |
| The drag preview has fewer samples | Low | 48 points a segment draw a smooth orbit at map scale; full quality on release |
| The burn bar adds a strip to the HUD | Low | 8 px under the existing lines |

## Future Enhancements

1. Pose every nozzle of a twin or quad engine (known-bugs).
2. A tracking-station harness check that presses End.
