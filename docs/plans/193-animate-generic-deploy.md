# 193-animate-generic-deploy.md — Cargo bays, service bays and shields open and close

**Status:** DONE (2026-10-12). 14 animate-generic parts toggle, save, animate and fly `A`/`B` cubes; reversers and claws hold their saved pose.
**Branch:** `193-animate-generic-deploy`
**From backlog:** `deployed-drag-cubes` (the `A`/`B` animate-generic part of it).

## Goal

A part with a `ModuleAnimateGeneric` deploy animation (cargo and service bays, the inflatable heat shield,
docking-port shields, ...) can be opened and closed from its part window and the action keys. It shows the animation,
saves and loads its state, and flies the drag cube of its state (`A`/`B`, blended through the transition).

## Problem

Nothing in `sim/` or `data/` reads `ModuleAnimateGeneric`. These parts sit in their stored pose forever, and their
`A`/`B` drag cubes resolve to one fixed label (plan 048's fallback). Plan 111 did the same job for gear, legs, panels,
antennas and radiators through `DeployState`, `CraftDeployStates`, `DragCubeBlend.ForDeployFraction` and
`DeployAnimationPresenter`. That path is reused here.

## M1 — census (decides the mapping)

A corpus-gated test (prints, asserts only that data loaded) over the install's parts: every part with
`ModuleAnimateGeneric`, with its `animationName`, the other keys that module carries, and how many such modules
each part has. Then, from `PartDatabase.cfg`, the part's cube labels and per-label total face area. Also: the
saved-state keys this module writes in stock `.craft` files (`animSwitch`, `animTime`, ... with value counts), and which
of these parts also carry `ModuleCargoBay`.

The parent decides from M1, never from a guess: which label is closed and which open (cube area, and the module's
default `animTime` against what the stock craft save), and which parts are in scope. Multi-module parts (lights,
ladders, intakes) are left out unless the census shows they matter for drag.

## M1 result (`AnimateGenericCensus193Tests`, corpus `GameData/Squad/Parts`, 358 parts)

- 19 of 358 parts carry `ModuleAnimateGeneric`, one module each; 18 of 19 have `A` and `B` cubes (`mk2LanderCabin_v2` has
  only `Default` and `useMultipleDragCubes = false`). 8 of 19 also carry `ModuleCargoBay`. The census did not cover
  the `M2X_*`/`M3X_*` folders, which stock craft also use.
- **Mapping `[P]`: cube `A` = animation time 1, `B` = time 0.** It fits every family:
  - `ServiceBay_125/250_v2`, `closedPosition = 0`: `B` is the X/Z-symmetric (closed cylinder) cube.
  - Mk2/Mk3 bays and the ramp, `closedPosition = 1`: `A` is the smaller (closed) cube, e.g. `mk3CargoBayL` 160.7 m²
    against 221.4 m².
  - `InflatableHeatShield`: `A` 220 m² (inflated) against 28 m².
  - Thrust reversers: `A` is larger (reverser out).
  - Docking ring and hull: `A` is larger (extended).
- Saved state (59 stock craft, 106 blocks): `animTime` 0 ×86, 1 ×19, 0.15 ×1 is the fraction. `animSpeed` per instance
  (1 ×76; also 0.25, 80, −10, …). `deployPercent` 100 ×97 (`allowDeployLimit` parts), `aniState`. No speed key in the
  part configs.
- **In scope:** the 6 bays and the ramp (`ServiceBay_125_v2`, `ServiceBay_250_v2`, `mk2CargoBayL/S`, `mk3CargoBayL/M/S`,
  `mk3CargoRamp`), docking `dockingPort1`, `dockingPortLateral`, `mk2DockingPort`, science `GooExperiment`,
  `science_module`, and `InflatableHeatShield` (one-shot: `disableAfterPlaying`). **Out:** `JetEngine` and
  `turboFanSize2` (thrust reversers: animating without reversing thrust would mislead) and `GrapplingDevice`/`smallClaw`
  (grapple). Out-of-scope parts still fly the cube of their saved `animTime`.

## M2 — sim state and control

`DeployState` per part for in-scope animate-generic parts, launched from the craft's saved state (else the module's
default). A transition at the speed the module gives (key from M1; `[H]` if none), and a part-window action plus
action-group hook following the existing toggle actions. Save/load in flight saves.

## M3 — drag

`DragCubeBlend.ForDeployFraction` resolves `A`/`B` per the M1 mapping, blended by fraction.

## M4 — presentation

`DeployAnimationPresenter` drives the module's `animationName` clip from the sim fraction, as plan 074 does for panels.

## Out of scope

`ModuleCargoBay` shielding of parts inside a bay (its own feature, like the fairing shielding of plan 131). Robotics,
part variants, science deploy.

## Verification

- Unit: resolver for `A`/`B`; launch state from a saved `.craft` block; a session test where the bay's drag at fixed
  airspeed changes between closed and open by the cube difference.
- Live (MCP): a bay part on a craft. Toggle it, check the deploy fraction ramps, the clip pose changes (screenshot
  before/after), and drag via `AeroNetAt` changes in the expected direction.

## Outcome

- Unit: `AnimateGenericDeploy193Tests` (13), `DeployAnimationDataTests` (+2). The corpus scope rule picks exactly the 14
  in-scope parts from data alone (no names in code). Suite: Data 749, Sim 2131. A delegated Data test file did not compile (a multi-line non-verbatim string); fixed at the gate, and `AGENTS.md` now says to count both result lines.
- Live, `Mallard` on the runway: presenters attach to both Mk3 bays, the ramp and the two thrust reversers. The bays
  launch at fraction 1 (closed, `closedPosition = 1`). `ExecutePartAction(..., "ToggleAnimation")` → fraction 0 after the 3 s `[H]` travel. The presenter box
  goes from 3.31 to 7.45 m wide, with captures closed and open (doors swung out). Cube drag at 160 m/s, AoA 0, 500 m:
  84,741 → 86,922 N.
- Note: the Mallard's bays launched with fraction 1, and the drawn result was closed. That matches the M1 mapping (time
  1 = closed for `closedPosition = 1`). The stock file's `animTime` for these blocks was not re-read here.
- Not done (backlog): `ModuleCargoBay` shielding of parts inside a bay (new stub `cargo-bay-shielding`), the thrust
  reversers as a real feature, grapple, the remaining cube families in `deployed-drag-cubes`. The editor action-group
  candidacy for the new toggle is unchanged.
