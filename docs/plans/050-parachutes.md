# 050-parachutes.md — Staged parachutes open, slow the capsule, and let it land

## Goal

A capsule with a stock parachute, staged during descent, should open the chute when the air is
thick enough, fully deploy near the ground, descend at a stock-like landing speed (about 8 m/s for
a Mk1 pod under one Mk16-XL), and cut the chute once landed. This closes the basic mission loop:
launch → coast → descend → land.

---

## Problem

### Parachutes do nothing today

Staging a parachute adds its instance id to the vessel's `ActivatedPartIds` (plan 046) and the
editor already gives chutes their own stage (`PartStagingEligibility.IsParachute`). Nothing in the
sim reads that for chutes: the part keeps flying with whatever drag cube `DragCubeLabelChoice`
picks. For the five stock chutes that is `PACKED` (a retracted/packed prefix, plan 048), which is
correct only until the chute should open. `known-bugs.md`, "Drag-cube label ignores deployment
state", is this gap.

### What the shipped data gives us (measured 2026-09-26)

**Module keys.** The five stock `ModuleParachute` parts (`parachuteSingle` Mk16, `parachuteLarge`
Mk16-XL, `parachuteRadial` Mk2-R, `radialDrogue` Mk12-R, `parachuteDrogue` Mk25) all carry:

| Key | Values seen | Reading |
|---|---|---|
| `minAirPressureToOpen` | 0.04 main, 0.02 drogue | Pressure (atm) above which an armed chute opens (semi-deploys) `[P]` |
| `deployAltitude` | 1000 main, 2500 drogue | Height above ground (m) at which a semi-deployed chute fully deploys `[P]` |
| `semiDeploymentSpeed` | 0.5 | Rate of the stowed → semi transition, 1/s (→ 2 s) `[H]` |
| `deploymentSpeed` | 0.12 main, 0.16667 drogue | Rate of the semi → full transition, 1/s (→ 8.3 s / 6 s) `[H]` |
| `autoCutSpeed` | 0.5 | Speed (m/s) below which a landed chute is cut `[P]` |
| `stowedDrag`/`semiDeployedDrag`/`fullyDeployedDrag` | 0.22 / 1–2 / 100–500 | Scalar drag of an older drag model; the drag cubes supersede them. Not used `[P]` |
| `chuteMaxTemp`, `machHeatMultBase`, … | | Chute heating/destruction. Out of scope |

The key names are the evidence; their exact semantics (units, which height) are readings, marked.

**Drag cubes.** Each chute ships `PACKED`, `SEMIDEPLOYED` and `DEPLOYED` cubes in
`PartDatabase.cfg`. Probe (`Headless --drag-cube-probe`, Mk16-XL, flow along part ∓Y, Mach 0.02,
ρ = 1.225): `PACKED` 1.50 m², `SEMIDEPLOYED` 5.83 m², `DEPLOYED` **234 m²**. For a Mk1 pod +
Mk16-XL (≈ 900 kg) that gives a sea-level terminal speed of √(2·900·9.81 / (1.225·234)) ≈
**7.8 m/s** with no new aerodynamics: the 048/049 drag path is enough once the right cube is used.

---

## Solution

### Decision 1 — a per-chute state machine in the sim

`sim/Craft/ParachuteState.cs` (pure, testable): per chute instance,

`Stowed` → (staged: id in `ActivatedPartIds`) → `Armed` → (ambient pressure ≥
`minAirPressureToOpen`) → `SemiDeploying` → `SemiDeployed` → (height above ground ≤
`deployAltitude`) → `Deploying` → `Deployed` → (landed and speed < `autoCutSpeed`, or manual cut)
→ `Cut`.

A deploy fraction advances at `semiDeploymentSpeed` / `deploymentSpeed` per second. Staged while
the pressure is already high enough and below `deployAltitude`: it passes straight through (semi
then full), not instantly to full. `Cut` detaches nothing in 050: the chute part stays on the
vessel with its `PACKED` cube (the canopy is gone; the cap is still there). `[H]`, recorded.

### Decision 2 — the chute's cube follows its state, via the existing occlusion record

`VesselDragOcclusion` gains `CubeOverrides` (part instance id → `DragCube`), which
`VesselAeroSampler` uses before the label lookup. The session rebuilds it each step from the chute
states: `PACKED` for Stowed/Armed/Cut, `SEMIDEPLOYED`/`DEPLOYED` when settled, and a linear blend of
face areas and coefficients between the two labels during a transition (`[H]`: the data gives the
end states, not the path). No new parameter threads through the physics chain: the occlusion record
already reaches `VesselAeroSampler`, and a `with` copy per step is cheap.

Rejected: switching labels instantly. At 234 m² the step from `SEMIDEPLOYED` to `DEPLOYED` would
be a ~40× drag jump in one frame, which the integrator and the attitude dynamics would feel as a
kick. The deploy rates in the module exist for this.

### Decision 3 — inputs the state machine needs

- **Ambient pressure** in atm: the session's `AmbientPressureAtm` (plan 047).
- **Height above ground**: the same radar altitude the HUD uses.
- **Landed**: the session's existing landed flag.
- Chute module keys: a new `ParachuteData` reader in `data/Parts/`, same pattern as
  `LiftingSurfaceData`, with the corpus test reporting matched/total.

### Decision 4 — test without new spawn machinery

1. **Unit:** state machine transitions (pressure, altitude, landing, rates, stage-while-low); cube
   blend (end points equal the labels; midpoint halfway); `ParachuteData` corpus parse (5 of 5).
2. **Headless:** the Editor-session reproduction (048's method) with a recovery craft: throttle cut
   early so the apex is a few km, stage decoupler + chute on the way down.
3. **Editor over MCP:** the 049 harness (`Launch`, `SetControls`, `PressStage`, F6 log), plus a
   harness hook to stage at a given descent altitude if MCP timing is too coarse.

Mid-air spawn stays out of scope.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Parts/ParachuteData.cs` | New | Read `ModuleParachute` keys per part |
| `sim/Craft/ParachuteState.cs` | New | State machine + deploy fraction |
| `sim/Aero/DragOcclusion.cs` | Modify | `VesselDragOcclusion.CubeOverrides` |
| `sim/Aero/VesselAeroSampler.cs` | Modify | Use the override cube first |
| `sim/Aero/DragCubeBlend.cs` | New (or in the sampler) | Linear blend of two cubes |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Step chute states; rebuild overrides; expose chute states for HUD/log |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Flight-log column for chute state/fraction |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Stage-at-altitude hook if needed |
| `tests/Periapsis.Sim.Tests/…` | New | Unit tests above |
| `docs/09-simulation-core.md` | Modify | `ModuleParachute` key table with confidence labels |
| `docs/plans/known-bugs.md` | Modify | Narrow the deployment-state entry; file canopy visuals, chute heat, save round-trip |
| `docs/00-project-plan.md` | Modify | Record the result |

---

## Implementation Order

1. `ParachuteData` + corpus test.
2. `ParachuteState` + unit tests.
3. Cube override + blend; `VesselAeroSampler` uses it; unit tests (a deployed chute's drag area
   equals the probe's 234 m² for the Mk16-XL).
4. Session wiring (step states each physics step, before the aero call); flight-log column.
5. Recovery craft (user builds: Mk16-XL on a Mk1 pod, decoupler, tank, engine; chute in its own
   stage). Headless run, then Editor over MCP.
6. Docs; `unity/sync-plugins.ps1`.

---

## Verification

**Unit:** transitions as above; blend end points; corpus 5 of 5 chutes parsed.

**Headless and Editor (recovery craft, chute staged on descent above 5 km):**

| Check | Target |
|---|---|
| Semi-deploy | at pressure ≥ 0.04 atm (report altitude) |
| Full deploy starts | at ≤ 1000 m above ground |
| Descent rate at 200 m | 7.8 m/s ± 15 % (the cube estimate); report the number |
| Touchdown | landed, not crashed; chute cut within a few seconds (speed < 0.5 m/s) |
| Peak deceleration during full deploy | reported; no single-step spike (blend works) |

The ~8 m/s figure is our cube arithmetic, not a stock measurement. If the user has a stock
descent-rate readout for the same craft, it is the real acceptance number.

**Regression:** full `dotnet test`; 048 ascent and 049 fin runs unchanged (no chutes on them).

**Out of scope (filed):** canopy visuals/animation in Unity, chute heating and destruction, chute
state in flight saves, drogue-specific behaviour beyond its own keys, mid-air spawn.
