# 023-flight-hud-and-orbital-ops.md — Flight HUD, Hold Modes, Docking and Transfer Planning (umbrella)

**Status: DONE** — `023a`, `023b`, `023c`, `023d`, `023e`, and `023f` all implemented (per 00-project-plan.md §4.3).
Architecture and shared decisions for the five parts.
This file has no task doc; nothing is implemented *directly* from it. Each part (`023a`–`023e`) has
its own plan and task doc and cites this file instead of repeating it.
**Correction, 2026-09-02:** the line above used to read "nothing is implemented from it", which
stopped being true when `023a` shipped.
**Created:** 2026-09-01
**Depends on:** 010 (flight keys, overlay, orbit line), 013 (`M` map / orbit framing), 015
(multi-vessel render), 021d (stability-assist and RCS *torque* toggles), 022 (hub loop —
HUD is flight-only, hidden in Space Center).

**Update 2026-09-03.** `024` (engine gimbal) and `025` (force vector overlay) are implemented, and `023b`'s hold-current mode landed early inside them because `T` was unusable without it. `023b` is now **NEEDS REVISION**: its error-to-rate cascade already exists, its mode selector is a button panel left of the navball rather than navball clicks (so the census row for that click is struck below), and everything past stability assist is deferred. It is also blocked on `026`, which fixes a control-authority defect that caps angular acceleration at a flat 0.125 rad/s^2 regardless of the craft's real torque — every hold mode built before that would feel equally feeble. The umbrella's unchanged-flight check remains only part done. **Also 2026-09-03:** player testing of 023a revealed three independent faults in the navball instrument: ball orientation (mesh-axis remap), marker frame conversion, and marker geometry/occlusion. These are split out as `023f` (a correction, not a feature), which blocks `023b`.  The faults and their root causes are recorded as corrections in 023a's problem statement.

> This is the **umbrella**: it holds the architecture and the decisions that all five parts
> share.

## Goal

Flying is a piloting job, not a debug readout. The player sees a navball, turns stability
assist toward a named direction, toggles RCS, approaches another craft with lateral
translation, places burn nodes on the orbit, and asks the planner for a Hohmann intercept
of another body. The hub loop from 022 stays the way in and out.

## Problem

M3 already launches, orbits, warps, and lands, but the only flight UI is `DebugOverlay`
(`OnGUI` numbers). Stability assist is a boolean rate-damper (`T`). RCS is a boolean
torque source (`R`) with no translation. There is no craft target, no relative docking
readout, no manoeuvre node the player can edit, and Hohmann exists only as a same-body
radius change in `tools/Headless`.

**Why this matters.** Without these, M3 is a physics demo you steer with WASD. The
standing plan’s Phase 3 HUD row (`10` §1.6) and M3’s remaining “feel” work are the same
gap.

## What already exists (do not rebuild)

| Piece | Where | What this family uses it for |
|---|---|---|
| Surface / Orbit / Docking view mode | `sim/Presentation/FlightViewMode.cs`, `V` on the host | Navball speed frame and docking-camera up |
| Stability assist + RCS torque toggles | `DemoFreePlaySession.RcsEnabled` / `StabilityAssistEnabled`; host `R` / `T` | HUD lamps; 023b extends assist from “damp rates” to “hold a direction” |
| Reaction-wheel then RCS torque, omnidirectional RCS parts | `FlightControls.ControlTorque` | Hold-mode rate commands still go through this. Translation (023c) is a *new* force path, not a reuse of torque |
| Impulsive node + preview | `ManoeuvreNode`, `RailsPropagator.PreviewManoeuvre` / `ExecuteManoeuvre` | 023d’s plan list and ghost orbit |
| Same-body Hohmann + phasing | `HohmannTransfer`, `HohmannPhase`, `HohmannPlanner` | 023e’s body intercept; planner today takes a radius, not a body |
| Multi-vessel world + dock bookkeeping | `World.AddVessel`, `TryDock`, `DockingProximity` | 023c target + capture. Capture is still a proximity gate, not port colliders |
| Vessel orbit line, map framing | `OrbitLineRenderer`, `SolarSystemCamera.IsMapView` (`M`) | Ghost orbit and node placement live on the map, not a new scene |
| Frame triad | `OrbitalBasis` (prograde / normal / radial) | Navball markers and hold targets |
| HUD construction style | `SpaceCenterUI`, `VesselEditor/ThrustHUD` (Canvas + TMP, built in `Start`) | Player HUD. Not `DebugOverlay` `OnGUI` |
| Editor staging list | `EditorAssemblyDraft.GetStages()`, `PartStagingEligibility`, `PartNameResolver`, `EditorStagingUI` numbering | 023a read-only flight stack. Drag / auto-stage / Unstaged stay in the VAB |
| Multi-vessel draw | `PlaceholderRenderer` / `PartVesselRenderer` walk `frame.Vessels` | A spawned docking target is already drawable |

## Shared decisions

1. **Function, not skin** (`10` §2.5, plan §9). HUD layout, chrome, and icons stay
   project-authored. **Exception for 023a:** load the ball from the player’s install at
   `GameData/Squad/Props/NavBall/` (`model.mu` + sibling DDS; object `NavSphere` in
   `prop.cfg`). Load during `LoadingScene` into `CacheManager` (derived mesh cache, not
   git). `WorldScene` only instantiates the template. Original HUD prefabs stay out
   (`10` §4). Do not pull `NavBallSpeedGaugeFrame` from `sharedassets7.assets`.

2. **View-models are pure.** Each frame, `sim/` emits an immutable HUD snapshot. Unity
   widgets bind to it. The only writes back into sim are explicit commands (toggle,
   set-hold, set-target, add/edit/delete node, plan-to-body, dock).

3. **Keys match the original defaults where this family implements them** (same rule as
   010: bindings are a functional convention, not a copied UI).

   | Key | Action | Part |
   |---|---|---|
   | `T` | Stability assist on/off (already bound) | 023b extends *what* it holds |
   | `R` | RCS on/off (already bound) | 023c translation respects this |
   | `H` / `N` | Translate fore / aft | 023c |
   | `I` / `K` | Translate up / down | 023c (user-requested laterals include IJKL) |
   | `J` / `L` | Translate left / right | 023c |
   | `V` | Camera / speed frame (already bound) — **do not steal** | 023a reads it |
   | `M` | Map / orbit framing (already bound) — **do not steal** | 023d places nodes in map view |
   | ~~Click navball marker~~ | ~~Set hold target to that marker~~ — **dropped 2026-09-03**: the
     selector is a button panel left of the navball, not a click target. See `023b` correction 3.
     No key or click binding is consumed, so the census below is unchanged | 023b |

   **`L` must be rebound first.** `PartVesselRenderer.UpdateDebugMarkerToggle` already
   binds `L` to the 020 CoM/CoT debug-marker toggle, and it is live in flight — the risk
   table in 023c missed this. 023c moves that toggle to **`F9`** (no function key is bound
   anywhere in the project, so this frees every letter for flight controls) and takes `L`
   for translate-right. Do this in 023c’s host block, not as a separate part, and note it
   in `020-vessel-attitude-dynamics-task.md` where `L` was recommended.

   Full flight key census at the time of writing (so a later part does not have to
   re-derive it): `W A S D Q E Z X Shift Ctrl R T V M Tab L G C Space , . / Esc
   Backspace`. After 023c: add `H N I J K Y Enter F9`, `L` changes owner. Still free:
   `B F O P U`, digits, remaining function keys.

   Staging stays `Space` (023a’s stack is read-only; it does not rebind activate). Warp stays
`,` `.` `/`. No new scene.

4. **Stability assist holds a direction by commanding body rates**, then the existing
   `ControlTorque` path. It must not call `FlightControls.Integrate` (kinematic slew).
   Player stick on an axis overrides that axis for the frame.

5. **RCS translation is a body-frame force**, omnidirectional per part (same
   simplification as 021d torque). It fires only when RCS is on, drains the same
   propellant, and is independent of reaction wheels. Torque and translation may both
   fire; mass flow is the sum. Per-nozzle `.mu` directions stay a future enhancement.

6. **A target is a vessel index**, distinct from camera focus. Bodies are not docking
   targets; they are 023e planner targets. Clearing the target is allowed. Docking
   camera-up (`FlightViewMode.Docking`) already exists; 023a/023c make it read
   target-relative velocity.

7. **Manoeuvre nodes are a list on the session**, not a new physics integrator. Preview
   is `PreviewManoeuvre` then `ForwardOrbitPath` as a second orbit line. Execution on
   rails is `ExecuteManoeuvre` when the player confirms (or when UT reaches the node
   while on rails). Flying the burn by hand in physics is allowed and is the default
   when the session is in physics; the node is a ghost + Δv budget, not an autopilot,
   until a later plan.

8. **Hohmann-to-body is same-parent, near-circular, coplanar.** From a parking orbit
   about the home body, the major moon is the acceptance case. The planner writes two
   nodes into 023d’s list (departure + circularisation at the target’s SMA) after
   waiting for `HohmannPhase`.
   “Near-circular” means 023e’s *piloting* tolerance (e ≤ 0.02), **not** the 1e-6
   constants already on `HohmannPlanner` / `HohmannPhase` / `RelativePhase` — those are
   numerical-test tolerances that no hand-flown orbit satisfies. See 023e “Tolerances”. Inclined / eccentric / different-parent (heliocentric
   escape from low home orbit) is refused with a message. That last case is M4, not
   this family.

9. **HUD is flight-only.** Hidden in Space Center (`WorldState.CurrentMode`).
   `DebugOverlay` stays as a developer dump; do not delete it. Do not hand-edit
   `.unity` files — `SceneBuilder` grows the new components; the user rebuilds
   `WorldScene`.

10. **Names.** Project-authored prose and UI strings: *stability assist*, *hold
    target*, *RCS*, *navball*, *manoeuvre node*, *home body*, *major moon*. No
    marks (`06`). Data literals (`Mun`, shader names, …) stay quoted data.

## Parts

| Part | Delivers | Depends on |
|---|---|---|
| **023a** | Navball + player flight HUD + numbered stage blocks + fuel bar (real drain; spawn reads editor `istg`) — **implemented**, `f46c9d9` | — |
| **023f** | **Corrections to 023a:** Ball orientation (mesh-axis remap; one value must work for both zenith and level flight), marker frame conversion (inertial → frame-local), marker geometry (quads with procedural symbols, billboarded occlusion). Vessel-forward marker deleted; screen-space nose reticle added — **implemented** | 023a. **Blocks** 023b (hold modes depend on correct ball orientation and marker placement) |
| **023b** | Hold targets (current, prograde/retro, normal, radial, target, anti-target). Click-marker to select. `T` still the master switch — **implemented** | 023a + 023f |
| **023c** | Craft target, distance/direction/relative-speed readout, IJKL+HN translation, dock when proximity allows — **implemented** | 023a + 023f (023b’s target-hold is optional and wires when both exist) |
| **023d** | Place / edit / delete manoeuvre nodes, ghost orbit, rails execute | 023a + 023f (map line). 023b adds a “hold to burn” mode once a node exists |
| **023e** | Pick a same-parent body, plan Hohmann, emit two nodes | 023d |

Implement in that order. 023b and 023c both touch `FlightControls` / the host input
path — do not parallel them. 023d may start after 023a if 023b/023c are not ready,
but 023e must not.

## Out of scope for the whole family

- Pixel-exact original HUD, original HUD prefabs, or any game art copied into the repo.
  023a loads `GameData/Squad/Props/NavBall/` at runtime; everything around the ball stays
  ours.
- Per-nozzle RCS transforms, engine gimbal, reaction-wheel electric charge (021d
  follow-ons). Engine gimbal is now planned separately as
  `docs/plans/024-engine-gimbal-thrust-vectoring.md`; it stays out of this family, and `023b`'s
  hold modes will inherit the authority it adds without depending on it.
- Docking-port alignment / capture colliders. Capture stays `World.TryDock` +
  `DockingProximity`.
- Map-view manoeuvre gizmos beyond “click the orbit line / HUD to add, sliders or
  keys to edit Δv”. No Lambert solver, no mid-course, no plane-change planner.
- Heliocentric transfer from low home orbit (M4).
- IVA, action groups, gear/light/brake, comms, a full resource panel (TWR / wet mass
  stay; 023a’s staging stack is the stage *list*, not tank contents).
- Updating `docs/00-project-plan.md` until the family actually ships.

## Unchanged-flight check (every part)

After each part: pad spawn, gravity turn, `T`/`R` still toggle, warp, staging,
`V`/`M`, hub → build → launch → return. A part that breaks the 022 loop is not done.
