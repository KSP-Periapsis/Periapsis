# 072-part-action-window.md — Right-click a part: information and manual actions

**Status:** DONE (2026-10-05). 072a, 072b and 072c accepted; deployables are state-only until part animations land (plan 074). Planned 2026-10-04. Three sub-plans delivered in order, each with its own gate:
**072a picking and read-only window**, **072b actions on existing mechanics**, **072c deployables**. One branch
per sub-plan (`072a-part-window`, `072b-part-actions`, `072c-deployables`).

## Goal

In flight, right-clicking any part of any loaded vessel opens a small window next to the cursor, titled with
the part's display name. It shows what that part is doing now: the resources it holds (fuel and oxidiser as
amount / capacity with a bar), its temperature, the crew aboard, the engine's thrust and throttle limit, the
state of a parachute, panel or leg. It also offers the actions that make sense for that part: stage this
part on its own, decouple or undock here, send a named crew member out, set an engine's thrust limit with a
slider, deploy or retract a solar panel or landing legs, deploy or cut a parachute. Several windows may be
open at once; each follows its part on screen and closes with its × button or when the part is gone. Escape belongs to the pause menu only. A pin button keeps a window open; any click outside the windows closes the unpinned ones.

## Problem (what exists today)

- **No part picking.** `PartVesselRenderer` (`unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs`) keeps
  vessel index → part GameObjects (`_vesselChildren`) and part definitions (`_vesselPartDefs`), but no
  collider, raycast or mouse hit test maps a screen point to a part instance id. Facility colliders exist
  (`SpaceCenter/FacilityCollisionBuilder.cs`) and must not be hit by mistake.
- **All actions are vessel-level.** Staging is the Space key through `FlightControls`
  (`DemoFreePlaySession.SetControls`, the staging block near `Staging.ActivateStage` and
  `World.SetActivatedPartIds`). Undock/decouple exist in `World` (`Undock`, `Decouple`, `DecouplerSplit`) but
  are only reached through staging and docking. EVA is per crew member (`GoEva(name)` in
  `DemoFreePlaySession.Eva.cs`) and is exposed only through the crew panel (`Crew/CrewPanel.cs`).
- **No thrust limiter.** Throttle is one vessel-wide value (`PERIAPSIS_THROTTLE` in the save). Engines read
  their thrust from the part catalogue; nothing scales a single engine.
- **No deploy state.** Solar panels (`data/Parts/SolarPanelData.cs`) always generate; `deployNormal` /
  `isTracking` are read but no part carries extended/retracted. Landing legs are a `WheelKind.Leg`
  (`data/Parts/WheelPartData.cs`) that are always out. There is no gear toggle key either.
- **Per-part resource data exists.** Every `ResourceTank` carries `OwnerPartInstanceId`
  (`sim/Resources/ResourceTank.cs`), so a part's contents are a filter over the vessel inventory.

## Solution

### Shared shape

A **sim-side query and command surface**, so the Unity window stays a thin view (same split as plan 071c):

- **Part info query** on the session: for (vessel index, part instance id) returns a plain snapshot: display
  name, part name, the tanks owned by that part (resource, amount, max), temperature and its limit (plan 070),
  crew names in that part, engine data (max thrust, current thrust, thrust limit, active/flamed out),
  parachute phase, deployable state, decoupler/docking-port presence. Built on demand only for open windows;
  no per-frame cost when none is open.
- **Part action list**: the same query returns the actions currently available for the part, each with a
  stable id, a label and an enabled flag with a reason when disabled ("not the vessel you control", "no free
  hatch", "in atmosphere too thin"). The UI renders whatever comes back; the rule of what is allowed lives in
  sim and is unit-tested.
- **Part command entry point** on the session: performs one action by id, returns null on success or an error
  string (same convention as `GoEva`). Commands apply between physics steps, exactly as staging does today.
- **Only the controlled vessel accepts commands** except read-only info, which works on any loaded vessel.
  Our choice, `[H]`; easy to relax later.

### 072a — picking and read-only window

1. **Picking.** Right-click casts a ray from the flight camera against the rendered part meshes of loaded
   vessels. Each part GameObject gets a marker component holding (vessel index, part instance id) and a
   collider on a dedicated "PartPick" layer, built from the part's render bounds (box per renderer, not mesh
   colliders, for cost). The ray only tests that layer. The renderer already rebuilds children when a vessel's
   layout changes; markers follow that rebuild so a split or a dock never leaves a stale id.
   Right-click must not clash with camera orbit: a right-click is a press and release within a few pixels and
   ~0.3 s; a drag stays a camera drag (constants grouped, public, `[H]`).
2. **Window.** IMGUI, matching `CrewPanel`: a small draggable window opened beside the click, then pinned to
   the part's screen position until dragged. Up to N windows (our choice: 4); a second right-click on the same
   part closes its window. Contents refresh at a modest rate (our choice: 5 Hz), not every frame.
3. **Read-only sections**: resources (fuel, oxidiser, monopropellant, electric charge, EVA propellant, each with
   a bar), temperature, crew, engine figures, parachute phase. Resource names shown are the catalogue's
   display names; units in the HUD's style.

### 072b — actions on mechanics that already exist

1. **Activate this part** (stage just this part): fires the part's own staging behaviour — ignite an engine,
   arm a parachute, fire a decoupler — without advancing the vessel's stage counter, by adding the part to
   `ActivatedPartIds` and running the same per-part activation the staging block runs for a whole stage. The
   staging block is refactored so whole-stage and single-part activation share one per-part path.
2. **Decouple here / undock here** on decouplers and docking ports: routes to the existing `World.Decouple` /
   `Undock` with this part as the split point; separation impulse as staging uses.
3. **Go outside: <name>** per crew member in this part, routed to `GoEva`; disabled with the existing reasons.
   For a part with no hatch, the same rule `GoEva` already applies.
4. **Engine thrust limit** slider, 0–100 % in 0.5 % steps: a per-part value stored on `WorldVessel` (part
   instance id → fraction), multiplied into that engine's thrust and fuel flow in the existing thrust
   accounting, saved under our own key `PERIAPSIS_THRUST_LIMITS` and loaded back (like
   `PERIAPSIS_LAUNCH_SITE`). The vessel throttle still applies on top. Also usable in the editor later (not
   here).
5. **Parachute deploy / cut** routed to the existing parachute state machine (deploy = arm now; cut = `Cut`).

### 072c — deployables (new state)

1. **Deploy state** per part on `WorldVessel` for parts with a deployable solar panel or a landing leg:
   retracted / extending / extended / retracting, with a fixed transition time (our choice, `[H]`, public
   constants). Saved under `PERIAPSIS_DEPLOY_STATES`.
2. **Effects.** A retracted deployable panel generates nothing; extended generates as today (fixed panels
   are not deployable and are unchanged). A retracted leg has no ground contact; extended is today's leg.
   Craft launch with deployables **retracted** for panels and **extended** for legs (our choice — matches what
   flights do today for legs so landing tests keep passing).
3. **Visuals.** Without a decoded deploy animation from the part models, the window and HUD show the state and
   the part's pose does not animate. If the model format doc names an animation clip we can sample, that is a
   follow-up (Future 1), not part of this plan. Do not guess transforms.
4. **Group toggle.** A key that toggles all legs on the controlled vessel (catalog entry `flight.gear`, default
   G) goes through the same command path, so the window and the key never disagree.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/PartInfoSnapshot.cs` | New | Plain info + action list for one part |
| `sim/Presentation/DemoFreePlaySession.PartActions.cs` | New | Info query, action list, command entry point |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Share per-part activation with staging; thrust-limit factor in thrust/flow; deploy gating of panels and legs |
| `sim/World/World.cs` | Modify | `WorldVessel` thrust limits and deploy states, setters, save/load writing |
| `sim/Save/FlightSave.cs`, `FlightVesselSnapshot.cs` | Modify | Read the two new keys |
| `sim/Craft/DeployState.cs` | New (072c) | Deploy phase and step |
| `data/Settings/InputActionCatalog.cs` | Modify (072c) | `flight.gear` |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | Pick markers and colliders on part children |
| `unity/Assets/Periapsis/Scripts/Parts/PartPickMarker.cs` | New | (vessel index, part id) on a part GameObject |
| `unity/Assets/Periapsis/Scripts/Parts/PartActionWindows.cs` | New | Click detection, window list, IMGUI drawing |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Pick-at-screen-point, open window, run action, read info |
| `unity/Assets/Periapsis/Scripts/InputBindings.cs` | Modify (072c) | Gear key |
| `tests/Periapsis.Sim.Tests/PartActionTests.cs` | New | Unit tests below |
| `docs/plans/known-bugs.md` | Modify if needed | Anything found and deferred |

## Implementation Order

1. 072a sim: info snapshot and query; tests.
2. 072a Unity: pick markers/colliders, click vs drag, windows read-only; harness hooks; live check.
3. 072b sim: shared per-part activation, decouple/undock here, EVA, chute, thrust limit with save; tests.
4. 072b Unity: action buttons and slider; live check on a two-stage craft.
5. 072c sim: deploy state, panel/leg gating, save, gear action; tests.
6. 072c Unity: buttons, key; live check on a lander.

## Verification

- **Unit (sim):**
  - A tank part's snapshot lists exactly the tanks with its owner id; amounts sum to the vessel total over all parts.
  - Activate-this-part on an engine ignites only that engine and leaves `CurrentStage` unchanged; whole-stage staging gives the same results as before the refactor (existing staging tests unchanged and green).
  - Decouple-here produces the same split as staging that decoupler.
  - Thrust limit 50 % halves thrust and fuel flow of that engine only; survives save/load; 0 % gives zero thrust and no flow.
  - Retracted panel generates 0; extended equals today's value; deploy takes the set time; state survives save/load.
  - Retracted legs give no ground contact; a lander with legs out lands as today.
  - Commands on a non-controlled vessel are refused with a reason; info still works.
- **Live (harness + Unity MCP, not handed back):**
  - Right-click on the pod, a tank and an engine of the user's test craft opens a window for that part (harness pick at the part's projected screen point returns its id); a right-drag still orbits the camera.
  - Tank window numbers match the HUD resource totals.
  - Thrust slider at 50 % visibly halves acceleration on the pad (measure with the harness).
  - Undock-here and EVA-from-window work; the window closes when its part leaves.
- **Regression:** the full sim suite; EVA, staging, docking and landing harness scenarios from plans 062–071.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Box colliders from render bounds are coarse on odd shapes | Low | Pick nearest hit; good enough for a click. Mesh colliders only if measured mis-picks |
| Right-click conflicts with camera orbit | Medium | Click threshold on time and distance; harness test both |
| Refactoring staging to share per-part activation changes a core path | High | Do it first in 072b with existing staging tests as the gate; no behaviour change allowed |
| No deploy animation decoded | Medium | State-only in 072c; say so in the window; follow-up plan |
| Legs launching extended differs from the reference behaviour | Low | Our choice, documented; a constant |
| IMGUI windows cost per frame | Low | Refresh data at 5 Hz, cap window count |

## Future Enhancements

1. Deploy animations once the model format's animation clips are decoded and sampled.
2. Thrust limit and deploy defaults set in the editor's part window.
3. Action groups (bind part actions to number keys).
4. Fuel transfer between tanks from two open windows.
5. Toggle crossfeed / disable a tank.
