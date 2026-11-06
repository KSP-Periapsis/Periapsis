# Plan 1487: per-frame CPU audit

**Branch:** `1487-cpu-audit`. **Status:** implemented.

## Goal

Owner (2026-11-05): "keeping cpu time low is a high priority, most players have modest computers." Measure where the main thread's time goes per frame in the scenes a player sits in, rank it, and fix
the per-frame work that need not run every frame, with no change to what is drawn or simulated. Plans 1485, 1494 and 1495 (the physics tick and rate) are only measured, not touched.

## 1. Method

`PERIAPSIS_FRAME_PROF=1` (and `=alloc`), `PERIAPSIS_QUALITY=0`, no frame cap, a fresh `-saves`/`-content-settings`/`-game-settings` per run, `PERIAPSIS_PART_LAPS=1` for the per-part laps. Scenes: `pad-idle`
with the Kerbal X (73 parts) and with `tools/gen-big-craft.py ... 8` (601 parts); `launch` with the 601-part craft; `map -site orbit`; `editor-perf -perf-craft <601 parts>`; `tour -tour-bodies 1` for the hub.
The machine is shared with other agents and a frame is vsync-bound at 16.7 ms in most scenes, so the scope means (ms per frame, our own main-thread work) are what is compared, runs repeated and a
baseline worktree of `origin/main` run beside the branch. A difference under about 15 % between two runs of the same build is noise here (the stock craft's `pose-nodes` ranged 1.29 to 2.37 ms
across eight runs of two identical builds).

## 2. What the numbers said (before, ms per frame of the scope; 601 parts unless noted)

| Scene | Top costs |
|---|---|
| Editor, 601-part craft, idle | `ed.camera` **11.5 to 12.2**; wall frame 22.0 ms. Everything else under 1.1 |
| Editor, pointer over the parts | `ed.camera` 10.6, `ed.editor-process` 2.8, `ed.hover-outline` 2.8 |
| Pad, 601 parts | `pose-nodes` 4.1 to 5.6 (`vn.pose-part` 2.7), `vessel-update` 3.0 to 4.3, `hud-update` 0.8 to 1.0, `session-step` 2.6 to 2.9; 959 KiB allocated a frame, GC pause 0.4 to 0.7 ms |
| Launch, 601 parts (burning) | `session-step` 4.65, `pose-nodes` 3.97, `hud-update` 1.4; 4.3 MB a frame, GC pause 1.3 ms; the allocation is `pw.advance-powered` (2.5 MB: tank feed 449 KiB, thruster groups 301 KiB) and the HUD snapshot (730 KiB) |
| Pad, Kerbal X | `engine.process-time` is the wall; ours: `pose-nodes` 1.3 to 2.4 (of which `pn.bodies` 0.7 to 0.8, `vessel-update` 0.4 to 0.7), `session-step` 1.0 to 1.4, `hud-update` 0.35 to 0.55; 240 KiB a frame |
| Map view | `pose-nodes` 3.3 with the craft hidden behind the map (it is posed anyway) |
| Hub | 6 ms frame, GPU 3.7 ms; nothing of ours above 0.3 ms |

Checked and found small (the candidates the owner named): lights (`vn.choose-lights` 0.005 ms), plumes at zero throttle (`vn.plumes` 0.056 ms for 65 plumes, a plume with no output already returns early),
crew portraits (`CrewPortraitTile` already redraws at 15 Hz, only while visible, one tile per frame, 112 px), terrain (`terrain.scheduler` 0.28 ms, 0.1 ms when the camera is still, a worst frame of 8 ms
while a body's terrain is first built), material and shader parameters (no scope above 0.2 ms). The sampling of those scopes is in the Outcome.

## 3. Fixes

1. **Editor camera** (`Editor/EditorCamera.cs`). `Pose` ran a sphere cast and up to a dozen rays against the building's shell collider every frame (a physics-space query, 10 to 12 ms with a big craft in the
   room) and wrote the camera transform. Its answer depends only on target, yaw, pitch, distance, hall box, wall use and tree membership (the shell does not move): a camera whose key is unchanged, that
   the wall is not still easing, keeps its pose. A camera a wall holds in is "held" even at rest, so the skip also covers a held camera whose easing has arrived (within 0.1 mm of where the wall lets it be).
2. **Map hides the craft** (`Boot.cs`). The map draws on its own render layers with its own camera, so the craft's 600 part nodes are not seen while it is open. The vessel is posed five times a second
   with the time it missed (every frame again from the frame the map closes).
3. **Heat and ablator maps** (`Boot.cs`, `DemoFreePlaySession.Thermal.cs`). A dictionary of all parts was built each frame from the readouts, which change once per thermal step. The session counts
   writes of the readouts (`ThermalReadoutsVersion`); the head refills one dictionary only when it changed.
4. **Navball** (`Ui/NavballView.cs`). The ball's own 3D world (4x multisampled, screen-sized since plan 1490) was drawn every frame. It is drawn when the ball turned (1e-6 on the basis), a marker moved,
   appeared or hid, the viewport was resized or the map swapped, and once a second whatever happened. A marker or ball that did not change is not written.
5. **Launch clamps** (`LaunchClampNodes.cs`, `VesselNodes.cs`). A clamp with no ground under it asked the probe every frame; it now asks again every half second or when it moved. An unfolded clamp (or one
   waiting for ground) whose holder was not written, whose site up turned less than 70 microradians since the last test and whose root is within 3 mm and 0.1 mrad of the root at the last test is not tested
   (its test reads the node's world position, which settles the pending transform of the whole chain). A clamp that still needs a redo is tested the next frame whatever else stands still.
6. **Part holders' visibility** (`VesselNodes.cs`). The loop read `Visible` of each of the 601 holders every frame to decide whether a broken part is hidden. Only this line writes a holder's
   visibility, so the holders it hid are kept by reference and the others are not asked.
7. **Profile scopes** added for the unscoped parts of `PoseNodes` (`pn.bodies`, `pn.flags`, `pn.site`, `pn.camera`, `pn.sky`, `pn.map`) and `vn.clamp-tested` (with `PERIAPSIS_PART_LAPS=1`).

Not done, with the number that says where it is: the sim-side allocation of a big craft (`pw.advance-powered` 2.5 MB a frame while burning, the HUD snapshot's thrust and fuel fraction over 600 parts,
`capture-frame` 270 KiB: one `RenderPartSnapshot` per part per frame) is the next target and touches the step code of plans 1485/1494, so it is left for its own plan. `pn.bodies` (17 bodies, a
`GlobalPosition` call and a few lookups each, 0.3 to 0.4 ms) could skip bodies whose terrain cannot be wanted.

## 4. Files

| File | Change |
|---|---|
| `godot/Scripts/Editor/EditorCamera.cs` | pose key and rest skip |
| `godot/Scripts/Boot.cs` | map pose interval, cached heat and ablator maps, `pn.*` scopes |
| `godot/Scripts/VesselNodes.cs` | clamp skip, hidden-holder set, `vn.clamp-tested` |
| `godot/Scripts/LaunchClampNodes.cs` | failed-probe back-off, `WaitingForGround` |
| `godot/Scripts/Ui/NavballView.cs` | render only on change |
| `sim/Presentation/DemoFreePlaySession.Thermal.cs` | `ThermalReadoutsVersion` |
| `tests/Periapsis.Sim.Tests/ThermalReadoutsVersionTests.cs`, `AblationTests.cs` | version tests (fixture made `internal`) |

## 5. Verification

Quick tier plus `ThermalReadoutsVersionTests`/`AblationTests`; `godot/` and the solution at 0 warnings; harness `editor-camera`, `editor`, `map`, `hud-layout`, `launch`, `heat`, `navballarc` exit 0 (`navball`
exits 1 on `origin/main` too); before and after `pad-idle`, `editor-perf` as above.

## Outcome

Before is a worktree of `origin/main`, after is this branch, run in turn on the same machine, `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_QUALITY=0`, vsync-bound frames (so the wall frame only falls
when our work was what held it up).

| Scene (601 parts unless noted) | Measure | Before | After |
|---|---|---|---|
| Editor, idle | wall frame mean / p95 (ms) | 18.1 to 22.0 / 20.9 to 33.6 | **7.3 to 7.7 / 9.1 to 9.5** |
| Editor, idle | `ed.camera` (ms a frame) | 10.2 to 12.2 | about 0 (not listed) |
| Editor, pointer over the parts | wall frame mean (ms) | 20.6 to 21.3 | **10.9 to 11.6** |
| Editor, dragging a part | wall frame mean (ms) | 15.5 to 16.1 | 15.9 to 18.5 (no change; camera is not still while placing) |
| Map scenario with the 601-part craft | `pose-nodes` / `vessel-update` (ms) | 67.5 / 63.2 | **6.8 / 4.2** |
| Map scenario with the 601-part craft | wall frame mean (ms) | 78.7 | **22.0** |
| Map scenario, Kerbal X | `pose-nodes` (ms) | 3.34 | 2.43 (one run each) |
| Pad, 601 parts | `pose-nodes` / `vessel-update` (ms) | 4.52 and 4.07 / 3.49 and 3.05 | 4.28 and 3.97 / 3.21 and 2.94 (inside the noise) |
| Pad, 601 parts | allocated a frame | 959 KiB | 930 KiB (the heat map; the rest is the sim side, section 3) |
| Pad, Kerbal X | `pose-nodes`, `session-step`, `hud-update` (ms), four runs each | 1.3 to 2.4, 0.9 to 2.1, 0.4 to 0.7 | 1.8 to 3.3, 1.4 to 2.4, 0.5 to 0.9 (a build that changes none of this work; the spread is the machine) |

What it shows. The editor's wall frame with a big craft in the room halved: one physics-space query per frame was more than half of it. A big craft in flight with the map open went from 79 to 22 ms
a frame (the map's own cost is the rest). The pad figures for the clamp skip, the visibility set and the heat map are inside the noise of this machine: they remove calls and a 57 KiB dictionary a
frame but are not what a 601-part craft costs. Stock-craft flight is bound by the engine's frame (`engine.process-time`), and our own scopes there sum to 3 to 5 ms.

Tests: quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1254 passed, Sim 5679 passed and 1 skipped (two `Passed!` lines); `ThermalReadoutsVersionTests` (2) and
`AblationTests` pass. Warnings: `dotnet build godot/Periapsis.Godot.csproj` 0, solution 0.

Left for its own plan: sim-side allocation of a burning 601-part craft (4.3 MB a frame, GC pause 1.3 ms), `pn.bodies` (0.3 to 0.4 ms for 17 bodies), `hud.twr`/`hud.fuel-fraction` over 600 parts
(0.7 ms), the 8 ms first frame of a body's terrain build, the editor's hover outline (2.8 ms while the pointer sweeps a big craft).
