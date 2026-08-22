# 019-atmosphere-and-drag.md — Real atmosphere, real drag, real lift

**Status: SKETCH.** Not a ready-to-implement plan. No task doc.

## Goal

Replace `sim/Aero`'s synthetic placeholder model — every file in it says so in its own doc
comment (`ExponentialAtmosphere`: "synthetic exponential atmosphere (design model — not stock
fidelity)"; `AeroProfile`: "no lift, no drag cubes — synthetic design"; `DragForce`: "dimensional
skeleton only") — with the real per-body atmosphere data and real per-part drag-cube/lifting-
surface data the corpus actually ships. A vessel's ascent profile, terminal velocity, and reentry
heating should come from stock numbers, not a made-up scale height and a flat `Cd·A`.

## Why this is its own plan

Atmosphere, drag, and lift are three separate stock systems (per-body atmosphere table, per-part
drag cube, per-part lifting-surface curve) that happen to combine into one force at flight time.
Each has its own data source and its own open question; bundling them avoids three plans that all
depend on the same `sim/Physics`/`sim/Aero` seam.

## Current state this plan builds on

- **Per-body atmosphere data is fully decoded, corpus-wide, for all 5 atmosphere-bearing stock
  bodies** (`format-docs/16-atmosphere-data.md`, mirrored to `docs/16-atmosphere-data.md`):
  sea-level pressure, mean molar mass, adiabatic index, and the full temperature-vs-altitude
  curve — cross-checked against real-world ISA constants for the home body and matching a
  published pressure figure exactly on 4 of 4 bodies where one could be located. **This is data
  extracted from the Unity `SerializedFile` assets** (`14-planetary-scene-data.md`'s container
  work), not from any `.cfg` text — a loader needs the asset-reading path, not just a config
  parser, to reach it.
- **`Physics.cfg`'s global aero scalars and curve families are decoded** (`docs/09-simulation-
  core.md` §1.4.1–§1.4.3): `dragMultiplier`, `dragCubeMultiplier`, `liftMultiplier`, and friends;
  the seven `DRAG_*` mach-indexed curve nodes (`DRAG_TIP`/`SURFACE`/`TAIL`/`MULTIPLIER`/`CD`/
  `CD_POWER`/`PSEUDOREYNOLDS`); the four `LIFTING_SURFACE_CURVES` sets (`Default`, `BodyLift`,
  `CapsuleBottom`, `SpeedBrake`). Curve evaluation itself (2-field vs 4-field Hermite) is `01` §6,
  already implemented wherever else this project reads a curve node.
- **Per-part drag-cube layout is now decoded and tested against real geometry** (`docs/09`
  §1.5.1, new). Confirmed: six `(area, coefficient, length)` triples in opposite pairs, ordered
  ±X/±Y/±Z on an unpermuted axis map, then bounds centre `(x,y,z)`, then bounds extent `(x,y,z)` —
  every alternative axis permutation fits 0 of 96 axis-asymmetric parts, and the centre/extent
  reading agrees with the part's real `.mu` mesh bounding box on 145 of 155 clean single-variant
  parts. Genuinely still open, split out as Q5a–Q5c: which face of each opposite pair is the `+`
  one; what the triple's third slot (a length, not a depth bounded by that axis — refuted) actually
  measures; and why 9 of 155 otherwise-clean entries are off by one uniform scale factor across all
  six centre/size fields (stale-cache `[H]`). None of the three blocks reading a cube correctly for
  the common case. **Variant-label vocabulary is also now characterised** (`format-docs/
  dragcubecensus.py`'s census): 36 distinct labels corpus-wide, per-part variant counts `{1: 341,
  2: 70, 3: 61, 4: 10, 5: 13, 9: 2}`, common label-set combinations named (`RETRACTED`/
  `EXTENDED_A`/`EXTENDED_B` for gear-like parts, `neutral`/`fullDeflectionPos`/`fullDeflectionNeg`
  for control surfaces, `Fairing`/`Clean` for shrouded parts, etc.) — the "how many variants, what
  do they mean" open question below is answered for *which labels exist*; *which label applies at a
  given animation state* still needs the part's own module state, not examined here.
- **`sim/Aero` is a placeholder by its own admission.** `AtmosphereSample`/`ExponentialAtmosphere`
  implement `ρ0·exp(−h/H)` with made-up constants; `AeroProfile`/`DragForce` implement flat
  point-mass `Cd·A` drag with no drag-cube, no lift, no per-face anything. `tools/Headless`'s
  `--atmosphere` flag exercises this placeholder, not stock data. None of `sim/Aero` currently
  reads anything from `16-atmosphere-data.md` or `PartDatabase.cfg` at all.
- **Thermal is a separate, already-placeholder system** (`sim/Thermal`) that consumes drag/heating
  output — out of scope here except as a downstream consumer to keep working.

## Likely contains

- A per-body atmosphere table loader reading `16-atmosphere-data.md`'s decoded structure (sea-
  level pressure/molar mass/adiabatic index/temperature curve) from the same asset-extraction path
  `data/Scene/` already uses for body radius/gravity/orbital elements (`14`/`15`), replacing
  `ExponentialAtmosphere`'s synthetic constants for any body that has one, with a documented
  fallback (synthetic/vacuum) for bodies that don't.
- A drag-cube consumer per `09` §1.5.1's now-decoded layout: read `PartDatabase.cfg`'s per-part
  cube(s), select the variant matching the part's current animation state (label vocabulary is
  characterised, see Current state — mapping a specific module's runtime state to a specific label
  is still open), and evaluate `sample_drag_cube` per `09` §1.5's abstract API against the velocity
  vector in the part's own frame.
- A lifting-surface consumer for `ModuleLiftingSurface`-bearing parts against the four named curve
  sets, `sample_lift` per the same abstract API.
- Global scalar/curve wiring from `Physics.cfg` (`dragMultiplier`, the `DRAG_*` mach curves, etc.)
  into whatever evaluates the above — currently nothing in `sim/Aero` reads `Physics.cfg` at all.

## Depends on

- `format-docs/16-atmosphere-data.md` (done) and whatever asset-reading plumbing already exists in
  `data/Scene/` for other per-body data (radius, gravity, orbital elements) — this plan reuses that
  path, it doesn't invent a new one.
- `09-simulation-core.md` §1.5.1's drag-cube layout research — **done**. Q5a–Q5c (see Current
  state) are narrow enough that a v1 can ship without them: the common-case read (area/coefficient/
  length per face, centre, extent) is confirmed, only which face is "+" and the third slot's exact
  meaning remain open, and both are refinements to a working evaluator, not blockers to having one.
- Note the 1-in-155 residual and the 9-in-155 stale-cache entries found during that research
  (§1.5.1): a loader that trusts `PartDatabase.cfg` literally will be right for the overwhelming
  majority of parts but should not assume every stored cube is internally consistent with the
  part's actual mesh.

## Open questions (for the real plan)

- **Which face of an opposite pair is `+`** (`09` Q5a) and **what the triple's third slot
  measures** (`09` Q5b) — both open, both narrow; a v1 drag-cube evaluator can plausibly ship with
  a documented guess on each (see `09` §1.5.1's own candidates) rather than blocking on them.
- **Mapping a part's live animation/module state to a specific drag-cube variant label** — the
  label vocabulary itself is now known (`09` §1.5.1, `format-docs/dragcubecensus.py`), but which
  module (gear, solar panel, fairing, control surface) drives the choice between e.g. `RETRACTED`/
  `EXTENDED_A`/`EXTENDED_B`, and whether intermediate animation states blend between cubes or snap,
  is not examined.
- **Which bodies lack atmosphere entirely**, and what `sim/Aero` should do there — `16-atmosphere-
  data.md` covers the 5 that have one; the fallback path for the other 12 is a design choice, not
  a data question.
- **Whether `Physics.cfg`'s thermal-adjacent scalars** (`machTemperatureScalar`, the Newtonian/mach
  blend band, etc., `09` §1.4.4) belong in this plan or stay with `sim/Thermal`'s own future plan —
  drag and reentry heating share the same velocity/density inputs but are otherwise separable.
- **Performance shape** — per-part drag-cube + lifting-surface evaluation is a real per-frame,
  per-part cost at higher part counts; whether this needs the same "prototype first" discipline
  `09`'s structural-dynamics item already calls for is worth deciding explicitly rather than
  discovering at 300 parts.

## Out of scope here

Thermal/heating's own model (`sim/Thermal`, separate system), atmospheric flight *effects* (heat
glow, sonic boom visuals — presentation, not physics), aerodynamic failure/breakup, and any body
whose atmosphere data hasn't been extracted (none currently — all 5 atmosphere-bearing stock
bodies are done — but a modded/expansion body without a decoded profile would fall back, not
block).
