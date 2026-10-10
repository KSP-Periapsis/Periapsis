# 154-internal-drag-model.md — aerodynamic surfaces take their drag from the surface curves, not the drag cube

**Status:** DONE (2026-10-10). Surfaces with `useInternalDragModel` skip their cube force; exposed a pre-existing supersonic pitch-down (known-bugs).
**Branch:** `154-internal-drag-model`
**Narrows:** known-bugs "Planes lift off only at ~200 m/s …" (plan 126 drag data point) and "Lifting-surface lift scale".

## Why (data-derived)

`ModuleLiftingSurface` / `ModuleControlSurface` / `ModuleAeroSurface` carry `useInternalDragModel`. Census of the
install (current trees, `zDeprecated` excluded; script in this plan's task notes):

| Module | `True` | `False` | absent |
|---|---|---|---|
| `ModuleControlSurface` | 24 | 0 | 0 |
| `ModuleAeroSurface` (airbrake) | 1 | 0 | 0 |
| `ModuleLiftingSurface` | 20 | 37 | 0 |

The split is total: **every** wing, fin, strake, connector, control surface, rotor/propeller blade and the airbrake
says `True` (45/45); **every** part whose lifting module is a body's (capsules `mk1pod_v2`, `mk1-3pod`, heat shields
`HeatShield0…3`, Mk2 fuselage/cockpits/bays, EVA suits) says `False` (37/37). Reading `[P]`: "internal drag model" is
the surface's own drag (`LIFTING_SURFACE` `drag` × `dragMach` × q × area × `liftDragMultiplier`, `Physics.cfg` line
226's description), used **instead of** the part's drag cube; `False` keeps the cube (a capsule is a body first).
`docs/09` currently says the key "does not affect this implementation".

Periapsis charges every surface both. Live baseline (`Mallard`, `PlaceOnReentry(3000, 150, 0, "prograde")`, 0.1 s,
`DragBreakdown`): **cube drag 152.5 kN, lift 46.6 kN**, AoA 0.3°. The two `airlinerMainWing` cubes alone are 46.3 kN
(CdA 6.33 m² each, scored on their broad ±Z faces while nearly edge-on).

## Change

1. `LiftingSurfaceEntry` gains `UseInternalDragModel` (bool). Parsed from the module; absent → `false` (keeps today's
   behaviour for any content that omits it; no stock module omits it).
2. `VesselAeroSampler.Sample`: for a part whose lifting entry has `UseInternalDragModel` and whose surface is not
   disabled, **skip the drag-cube force and torque** (the lifting-surface path already adds its curve drag). The cube
   is still used for everything else (occlusion of neighbours, heating exposure, body-lift exclusion, the breakdown's
   reporting may show it as 0). A part whose lifting surface is disabled (`DisabledLiftingSurfaces`) keeps its cube.
3. `docs/09` §(lifting surfaces): replace "does not affect this implementation" with the rule, the census, `[P]`.

## Tests

- Data: corpus census test — counted per part entry (the parser keeps one entry per part): 60 entries, 36 `true`
  (all 16 control/airbrake entries and 20 wings), 24 `false`, every one a body part. The 45/37 above counts modules.
- Sim: a part with a cube and a lifting entry, `UseInternalDragModel = true` → no cube force (drag = surface drag
  only); `false` → cube force as before (exactly the old numbers). Occlusion still computed from the cube.

## Acceptance (live, PeriapsisHarness)

- `Mallard` baseline case above: record cube drag, lift, L/D before/after.
- `Aeris 4A` from the runway, stage, `ClimbReport(300, 15)`: lift-off speed and climb rate before (lift-off between
  20–30 s at ~150–195 m/s; at 300 s 5.0 km, 275 m/s, Mach 0.87) / after.
- Rocket regression: `Kerbal X` `AscentToOrbitReport()` still reaches orbit (fins are surfaces too); a finned
  `launch.craft`-style stack stays stable.

## Outcome

- `LiftingSurfaceEntry.UseInternalDragModel`; `VesselAeroSampler` skips the cube force/torque for such a surface while
  it acts (not disabled, curve set known — so the six `Custom`-curve rotor blades, which make no lift, keep their cube).
  The cube is still sampled (occlusion, breakdown). Switch `VesselAeroSampler.InternalDragModelEnabled` (harness
  `SetInternalDragModel`) for A/B. `docs/09` updated. Data 736, Sim 2041.
- **`Mallard`, 3 km, 150 m/s, AoA 0.3°:** total drag **152.5 → 65.7 kN**, lift 46.6 → 40.5 kN (L/D 0.31 → 0.62). The
  rest is mostly deployed gear (2 × 12.4 kN) and the Mk3 fuselage/ramp.
- **`Aeris 4A`, `ClimbReport(300, 15)`:** before: lift-off ~25 s, 5.0 km at 300 s, never above Mach 0.87. After: it
  accelerates to Mach 1.0 at 200 m by 32 s, then pitches down/up through ±30° and crashes at ~41 s.
- **A/B at Mach > 1 (no input, 3 km):** with the rule **off**, 420 m/s also tumbles (AoA −81° at 3 s); at 360 m/s it
  only survives because drag brings it under Mach 1 within 2 s. The supersonic pitch-down is pre-existing; this
  plan lets the plane reach it. Filed in known-bugs as the next plan.
- **`Kerbal X` ascent:** orbit 79.7 × 71.2 km, 3,182 kg LF left (3,175 before). Fins unchanged in effect.
