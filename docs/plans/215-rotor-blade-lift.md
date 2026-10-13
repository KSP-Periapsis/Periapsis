# 215-rotor-blade-lift.md — Blades with their own lift curves make lift

**Status:** DONE (2026-10-13). The 9 Custom-curve blades use their inline curves; spinning rotors wait for robotics.
**Branch:** `215-rotor-blade-lift`
**From backlog:** `rotor-blade-lift`.

## Goal

The stock blades that name `liftingSurfaceCurve = Custom` and carry their own curves make lift and drag like any other
lifting surface. There are no rotors yet (no robotics), so this lets blades fly as fixed wings and fins; spinning rotors
are a later plan.

## Problem

Plan 049's reader keeps the curve-set name, and the sampler skips a surface whose set `Physics.cfg` does not define.
`Custom` is not defined there, so 6 stock blades make no lift.

## M1 — census

Corpus-gated test: every part whose lifting-surface module names a curve set not in `Physics.cfg`; the inline curve
nodes it carries (node names, key counts, the same four curves `Physics.cfg` sets have or a subset), and whether stock
craft use these parts. Recorded in the spec that covers lifting surfaces (the one plan 049 cites), with labels.

## Rules

- A module naming `Custom` (or any set name absent from `Physics.cfg`) uses its inline curves for the curves it defines
  and the `Default` set for any it lacks [P].
- Everything else about the surface (area, deflection, drag cubes) is unchanged.

## Verification

- Unit: a synthetic Custom part samples its inline curve (assert against the config keys), a missing curve falls back to
  `Default`.
- Corpus: 6 of 6 blades resolve to a curve set; 0 surfaces skipped for an unknown set.
- Live: the harness's aero report for a craft with a blade (or a test craft) shows nonzero lift at an angle of attack.
- Regression: two `Passed!` lines.

## Outcome (M1 + rules, 2026-10-13)

- Census (docs/09 §1.4.4): 9 of 72 surface parts name `Custom` (not 6 as the stub said), all `ModuleControlSurface`, all with the four inline curves named `liftCurve`/`liftMachCurve`/`dragCurve`/`dragMachCurve`; 6 of 220 stock craft use them.
- `PhysicsConfig.ResolveSurfaceCurveSet(entry)` is the one resolver; the sampler, internal-drag check and control-surface response use it.

- Live, stock `Arrow-E` (`GameData/SquadExpansion/Serenity/Ships/SPH/Arrow-E.craft`) at 500 m, 100 m/s, AoA 7 deg:
  each of the 8 `mediumPropeller` blades reports 79 N up and 789 N rearward (blades nearly broadside to the flow on a
  stopped rotor). `SurfaceForceAxes` does not split surface from cube force, so the inline-curve path is proven by the
  unit tests, not by this reading. Suite: Data 792, Sim 2286.
