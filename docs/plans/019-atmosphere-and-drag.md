# 019-atmosphere-and-drag.md — Real atmosphere, real drag data, real lift data

**Status: PLAN.** Supersedes the SKETCH content this file previously held. Companion task doc:
`docs/plans/019-atmosphere-and-drag-task.md`.

> **Update 2026-10-10 (plan 146).** The scale-height placeholder and `Q-16-pressure-model` below are superseded: the install
> stores a pressure curve (`docs/16` §5.5) and `StockAtmosphere` now samples it. The text is kept as history.

## Goal

A vessel's ascent profile and reentry heating should be computed from the numbers the stock game
actually ships — real per-body atmosphere density/pressure/temperature, real per-part drag-cube
geometry, real per-part lifting-surface curves — instead of `sim/Aero`'s current made-up
exponential-atmosphere and flat `Cd·A` placeholder. This plan delivers that data pipeline end to
end and swaps it into the existing point-mass drag/thermal path. It stops short of one thing: it
does **not** make a live assembled vessel fly with a per-part, attitude-aware drag/lift force,
because that requires vessel orientation tracking that does not exist anywhere in `sim/Physics`
today (see **Why per-part force integration is out of scope** below). That is real, valuable,
separable follow-on work, not a corner cut to save time.

## Why this is its own plan

Atmosphere, drag, and lift are three separate stock systems (per-body atmosphere table, per-part
drag cube, per-part lifting-surface curve) that happen to combine into one force at flight time.
Each has its own data source and its own open question; bundling them avoids three plans that all
depend on the same `sim/Physics`/`sim/Aero` seam and the same new curve evaluator.

## Current state this plan builds on

- **Per-body atmosphere data is fully decoded, corpus-wide, for all 5 atmosphere-bearing stock
  bodies** (`docs/16-atmosphere-data.md`, now at draft 2): sea-level pressure (kPa), mean molar mass
  (kg/mol), adiabatic index, and a temperature-vs-altitude `AnimationCurve` (28-byte Unity
  `Keyframe` structs). Cross-checked against real-world ISA constants for Kerbin and matching a
  published pressure figure exactly on 4 of 5 bodies (Laythe `[P]`). This is read from the Unity
  `SerializedFile` (`sharedassets9.assets`), at the **same offset anchor and Group A/B split**
  `data/Scene/CelestialBodyReader.cs` already uses for radius/gravity (`+396`/`+400` past each
  body's `MonoBehaviour` object start).
- **A second `AnimationCurve` immediately follows the temperature curve; its full corpus dump (all
  5 bodies) has now settled two things** (docs/16 draft 2, §5): it is **not** a pressure curve — the
  pressure-correlation hypothesis is refuted on 5/5 bodies (no consistent relationship to sea-level
  pressure; Eve's `value[0]` is exactly zero) — and it is **not** keyed by altitude in metres either
  (all 5 bodies' curves end at exactly `time=90` despite `atmosphereDepth` spanning 50,000–200,000
  m). It's narrowed to a temperature-bias curve over some fixed 0–90° domain (latitude or solar
  angle, not yet distinguished — `[H]`). **A confirmed pressure curve, if one exists at all, is not
  this field** — it may be elsewhere in the object (unexamined) or may not be stored. This directly
  answers this plan's earlier open question about whether the second curve could be reused as a
  pressure source: it cannot.
- **The presence test for "does this body have atmosphere data" changed in draft 2.** The original
  heuristic (total `CelestialBody` object size, 1,248–1,252 bytes = no atmosphere) is no longer
  reliable: `Sun` is a 17,712-byte object — well outside that range — yet has a **default,
  Unity-empty second curve** (`N2=1`, matching the 11 truly-atmosphereless bodies) alongside a
  **genuinely populated temperature curve** (real keyframes, ISA-unrelated but internally
  consistent, ~1.1% of the Sun's real photosphere temperature — logged as new open question `16`
  §6 Q6, not blocking). The reliable test for "is this one of the 5 atmosphere-bearing bodies" is
  **both curves populated** (`N`>0 and `N2`>1), which is still exactly Kerbin/Eve/Duna/Laythe/Jool
  — `Sun` has curve 1 but not curve 2 and is correctly excluded.
- **A tracked follow-up question exists for the pressure-model choice this plan has to make now**:
  `format-docs/observations/QUEUE.md`'s `Q-16-pressure-model` asks, behaviorally, whether in-game
  pressure-vs-altitude actually follows isothermal exponential decay or a temperature-curve-derived
  formula, and is marked **P0 for this plan** precisely because 019 ships a documented placeholder
  pending that answer (see Solution below). It requires driving the actual game, not more corpus
  reading, and is not yet done.
- **`Physics.cfg`'s global aero scalars and curve families are decoded** (`docs/09-simulation-
  core.md` §1.4.1–§1.4.3): `dragMultiplier`, `dragCubeMultiplier`, `angularDragMultiplier`,
  `liftMultiplier`, `liftDragMultiplier`, `bodyLiftMultiplier`, `partRBMassMin`; the seven `DRAG_*`
  mach-indexed curve nodes (`DRAG_TIP`/`SURFACE`/`TAIL`/`MULTIPLIER`/`CD`/`CD_POWER`/
  `PSEUDOREYNOLDS`); the four `LIFTING_SURFACE_CURVES` sets (`Default`, `BodyLift`,
  `CapsuleBottom`, `SpeedBrake`). **Nothing in the codebase parses `Physics.cfg` today** — this is
  new territory, not a rewire of an existing loader.
- **Per-part drag-cube layout is decoded and tested against real geometry** (`docs/09` §1.5.1):
  six `(area, coefficient, length)` triples in opposite pairs, ordered ±X/±Y/±Z on an unpermuted
  axis map, then bounds centre `(x,y,z)`, then bounds extent `(x,y,z)` — confirmed against `.mu`
  mesh bounding boxes on 145/155 clean single-variant parts. Two narrow gaps remain open (which
  face of each pair is "+", Q5a; what the third slot measures if not axis depth, Q5b — both
  refinements to a working reader, not blockers). **`PartDatabase.cfg` is referenced nowhere in the
  codebase today** — no reader exists.
- **The generic container parser** (`data/Config/ConfigParser.cs`, `ConfigNode`/`ConfigFile`) reads
  `.cfg`/`.craft`/`.sfs`/`.loadmeta` uniformly; `PartDatabase.cfg` and `Physics.cfg` are the same
  text format and should go through the same parser, the way `data/Parts/PartDefinition.cs` already
  does for `PART` nodes.
- **`sim/Aero` is a placeholder by its own admission.** `AtmosphereSample`/`ExponentialAtmosphere`
  implement `ρ0·exp(−h/H)` with made-up constants and only ever populate `Density` (never
  `Pressure`/`Temperature`, though `AtmosphereSample` has fields for both). `AeroProfile`/
  `DragForce` implement flat point-mass `Cd·A` drag with no drag-cube, no lift, no per-face
  anything. `tools/Headless`'s `--atmosphere` flag exercises this placeholder end to end: it looks
  up an `ExponentialAtmosphere` built from a hand-authored `atmRho0`/`atmScaleHeight`/`atmTop`
  triple in `sim/Config/BodyCatalogueConfig.cs` (today only satisfiable by hand-editing catalogue
  text — `data/Scene/StockBodyConfigGenerator.cs` only ever emits `atmTop`, never `atmRho0`/
  `atmScaleHeight`) and a hardcoded demo `Cd`/`A`.
- **No curve evaluator exists anywhere in the codebase.** `docs/01-config-container-format.md` §6
  documents the 2-field (implicit tangent) vs 4-field (explicit tangent) cubic-Hermite keyframe
  *format*; nothing implements the *math*. Both the `Physics.cfg` `DRAG_*`/`LIFTING_SURFACE_CURVES`
  nodes (text format) and the atmosphere temperature curve (binary `Keyframe` structs) need this
  same evaluator — it is a new, shared, engine-agnostic piece of math, not a rewire.
- **`sim/Thermal/ThermalModel.cs`** is the one existing downstream consumer of atmosphere/aero data:
  its `ComputePowers`/`Step` methods take an `ExponentialAtmosphere?` and read `.Density` off an
  `AtmosphereSample`, and take an `AeroProfile?`/explicit reference area for the convective term.
  Thermal's own model stays a placeholder (separate future plan) but its call shape has to keep
  compiling and behaving sensibly against whatever atmosphere type replaces `ExponentialAtmosphere`.
- **There is no vessel attitude (orientation) anywhere in `sim/Physics`.** `PhysicsState` (docs/09
  §2.4, PHYSICS mode) carries only `Position`/`Velocity`/`Mass`/`UniversalTime` — no orientation
  quaternion, no per-part pose. `WorldVessel` (`sim/World/World.cs`) carries an on-rails
  `RailsVessel` plus optional `AssemblyParts` (the vessel-editor craft-tree from plans 017/018) but
  those parts have editor-frame offsets, not a flight-time world pose relative to a moving,
  rotating vessel. This matters for scope — see next section.

## Why per-part force integration is out of scope

Stock drag/lift is evaluated **per part, in that part's own frame**, against the vessel's velocity
*direction rotated into that frame* — this is the entire reason `DRAG_TIP`/`SURFACE`/`TAIL` and the
six-face drag cube exist: which face is "into the wind" depends on how the part (and the vessel
it's attached to) is oriented, not just on speed. Composing a physically meaningful drag/lift force
for a live vessel therefore requires:

1. A vessel orientation (attitude) that evolves under torque, or is at least fixed/prograde-locked
   for a first cut.
2. Each part's pose relative to that vessel orientation (today only available in the editor's
   static assembly frame, per plan 017/018 — not connected to `PhysicsState` at all).

Building that is a real, separate undertaking touching `sim/Physics/PoweredPhysics.cs` and
`sim/Physics/FlightControls.cs`, not a corner of this plan. Attempting it here would produce either
a half-finished attitude model bolted onto a plan about data decoding, or a drag/lift evaluator that
silently assumes some fixed orientation (e.g. "always prograde") without saying so — both are worse
than shipping the data pipeline and the pure evaluator functions now, fully tested in isolation, and
naming the integration gap explicitly as follow-on work.

**What this plan does instead:** it makes the drag-cube and lifting-surface *data* real and the
`sample_drag_cube`/`sample_lift` *math* real and unit-tested against fixtures, exposes both through
a new `tools/Headless` diagnostic mode that evaluates a single named part/cube/curve-set against an
explicit direction/mach/density the caller supplies (no vessel attitude needed for that), and — the
part that *does* reach live flight — replaces the atmosphere `ExponentialAtmosphere` placeholder
with real per-body density/pressure/temperature everywhere `DragForce`/`ThermalModel` already run.
Real atmosphere alone already changes ascent profile and reentry heating numbers; it needs no
attitude model because point-mass drag never needed vessel orientation, only |velocity|.

## Solution

### New shared curve evaluator (`Periapsis.Sim.Curves`)

A new `sim/Curves/` folder holds a source-agnostic keyframe type and a Hermite evaluator (2-field
implicit-tangent and 4-field explicit-tangent, per docs/01 §6), independent of where the keyframes
came from. Both the text-format `Physics.cfg` curves and the binary atmosphere temperature curve
decode into this same keyframe type, so the evaluator is written and tested once.

### Text-curve parsing joins the generic config layer

A new `data/Config/CurveNode.cs` parses a `ConfigNode`'s array-valued curve keys (the `key = <n>
<values...>` syntax docs/01 §6 already specifies) into the shared keyframe list — a format-level
concern, alongside `ConfigParser`, not a sim concern.

### `Physics.cfg` becomes a real, parsed stock file

A new `data/Physics/PhysicsConfig.cs` reads `Physics.cfg` through the existing `ConfigParser`
(same discipline `data/Parts/PartDefinition.cs` already applies to `PART` nodes) into a typed
record: the aero scalar fields, the seven `DRAG_*` curves (via `CurveNode`), and the four
`LIFTING_SURFACE_CURVES` sets. The exact nesting of `LIFTING_SURFACE_CURVES`'s sub-curves inside
each named set is not established in `docs/09` beyond "four named sets" — the task doc tells the
implementer to inspect an actual `Physics.cfg` from the corpus and confirm the nested node/key
shape before writing the parser, rather than guessing it here.

### Real per-body atmosphere replaces the synthetic one

A new `data/Scene/AtmosphereReader.cs`, parallel to `data/Scene/CelestialBodyReader.cs`, walks the
same enumerated `CelestialBody` `MonoBehaviour` objects and decodes the atmosphere block for bodies
that have one. Per docs/16 draft 2, "has one" means **both curves populated** (`N`>0 and `N2`>1) —
not the object-size heuristic draft 1 used, which `Sun` (large object, populated temperature curve,
default second curve) now disproves as a general test. This correctly yields the same 5 bodies
(Kerbin, Eve, Duna, Laythe, Jool) and correctly excludes `Sun`. The reader reads the temperature
curve into the shared keyframe type and reads (but does not interpret) the second curve's raw
keyframes — now known to be a temperature-bias-like quantity over a fixed 0–90° domain, not a
pressure curve (draft 2 §5, refuted) — so the reader stays byte-consistent without inventing
meaning for it.

A new `sim/Aero/StockAtmosphere.cs` is the physical model built from that data — deliberately **not**
using the temperature curve's shape to drive pressure/density at altitude, because whether stock
physics uses temperature that way at all is unconfirmed (`docs/16` §5/§6 Q1/Q4; the second,
undecoded curve is an explicit candidate for "the real pressure curve," and the decoded curve may
equally be a science-instrument-only reading with no bearing on density). Concretely:

- **Sea-level density** is computed once via the ideal gas law from sea-level pressure, mean molar
  mass, and the temperature curve's single altitude-zero keyframe (a confirmed, ISA-matching value)
  — this is a single-point plug-in to convert a known pressure into a known density, not a claim
  about how pressure or temperature vary with altitude.
- **Altitude falloff** for density (and, by the same isothermal proportionality, pressure) uses a
  documented, explicit scale-height convention derived only from the decoded atmosphere depth (e.g.
  the depth at which density is by convention some small fixed fraction of sea-level density) — not
  from the temperature curve's shape. This reuses the existing, already-tested
  `sim/Aero/ExponentialAtmosphere.cs` engine internally, built with real per-body sea-level density
  and this derived scale height instead of today's hand-picked constants.
- **The temperature curve itself** is still decoded and exposed via `StockAtmosphere.Temperature
  (altitude)` (through the shared curve evaluator) — it is real, ISA-matching data — but for a
  narrower, genuinely physics-necessary purpose: local speed of sound / Mach number, which is what
  the `DRAG_*` mach-indexed curves need to be evaluated at all (Block 5 in the task doc). It plays
  no role in this plan's density/pressure model.

This scoping was confirmed with the user precisely because "does temperature drive pressure" is
unresolved in the spec and matters for correctness — see `docs/16` §6 Q1/Q4, left open, and tracked
as `Q-16-pressure-model` in `format-docs/observations/QUEUE.md` (P0 for this plan, not yet answered
— it requires driving the actual game). When that question is answered, `StockAtmosphere`'s
falloff convention is the one place to update, by design.

Because `sim/Aero`'s callers (`DragForce`, `ThermalModel`, `tools/Headless`, and the
`sim/Config`/`data/Scene` wiring) currently pass `ExponentialAtmosphere` around as a concrete type,
and now need to pass *either* that (fallback, for the 12 bodies without decoded atmosphere data) or
`StockAtmosphere` (for the 5 that have it), a small new wrapper —
`sim/Aero/AtmosphereSource.cs` — holds one-or-the-other and exposes the same `Sample*` shape
`ExponentialAtmosphere` already has, populating `Pressure`/`Temperature` on `AtmosphereSample`
whenever the source is `StockAtmosphere` (a capability the synthetic model never had). Every
current call site that takes `ExponentialAtmosphere` is updated to take `AtmosphereSource` instead;
`ExponentialAtmosphere` itself is unchanged and keeps being the fallback for undecoded bodies.

### The extraction → config → sim pipeline is extended, not replaced

`data/Scene/StockBodyConfigGenerator.cs` gains new `BODY` keys (sea-level pressure, molar mass,
adiabatic index, and the temperature curve serialised in the same generic curve-key text format
`CurveNode` parses) for the 5 bodies `AtmosphereReader` covers, alongside the `atmTop` line it
already writes. `sim/Config/BodyCatalogueConfig.cs`'s `FromNode` gains the parsing for those new
keys and builds an `AtmosphereSource` wrapping a `StockAtmosphere` when they're present, or the
existing `ExponentialAtmosphere` branch when only the legacy three-scalar keys are present (kept
for hand-authored fixtures/tests), or nothing for bodies with neither. `BodyCatalogue.Atmospheres`
changes from `IReadOnlyDictionary<int, ExponentialAtmosphere>` to
`IReadOnlyDictionary<int, AtmosphereSource>`.

### Drag-cube and lifting-surface data become readable, and evaluable in isolation

A new `data/Parts/DragCubeSet.cs` parses `PartDatabase.cfg` (same `ConfigParser` path) into a
per-part, per-label `DragCube` record: the six faces (kept as the three unordered axis pairs per
the open Q5a face-polarity question — a documented interim convention, not a guess dressed as fact),
centre, and extent. A new `sim/Aero/DragCubeSampler.cs` implements `sample_drag_cube` per docs/09
§1.5's abstract signature, folding in the `DRAG_*` curves and global multipliers from
`PhysicsConfig`. A new `sim/Aero/LiftingSurfaceSampler.cs` implements `sample_lift` the same way
against one of the four `LIFTING_SURFACE_CURVES` sets. Both are pure functions over explicit inputs
(cube/curve-set, direction, mach, density) — no vessel, no attitude, directly unit-testable against
hand-built fixtures the way `docs/09` itself suggests ("pinned by fixture tests").

### The live point-mass path gets real atmosphere now, real drag-cube data later

`sim/Aero/DragForce.cs`'s existing flat `AeroProfile` (`Cd·A`) composition is kept for v1's actual
force output — only its atmosphere input changes, from `ExponentialAtmosphere` to `AtmosphereSource`.
This means ascent/reentry numbers immediately reflect real density (and, via `ThermalModel`, real
temperature) for the 5 decoded bodies, without waiting on vessel attitude. The drag-cube/lifting-
surface evaluators exist, are tested, and are reachable from `tools/Headless` for inspection — they
are not yet folded into `DragForce`'s per-vessel output, and the plan says so rather than pretending
otherwise.

### `tools/Headless` gets a real atmosphere and two new probe modes

`--atmosphere` is rewired to build an `AtmosphereSource` (real `StockAtmosphere` where the body has
one, `ExponentialAtmosphere` fallback otherwise) instead of requiring hand-authored `atm*` fields.
Two new flags — names and exact argument shape are the implementer's to fit to the existing CLI
argument-parsing convention in `tools/Headless/Program.cs` — print a `sample_drag_cube`/`sample_lift`
evaluation for an explicit part/label/curve-set + direction + mach + density, so the new evaluators
are reachable without needing a flying vessel.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Curves/Keyframe.cs` | New | Shared keyframe type for both curve sources |
| `sim/Curves/HermiteCurve.cs` | New | 2-field/4-field cubic-Hermite evaluator (docs/01 §6) |
| `data/Config/CurveNode.cs` | New | Parses text-format curve keys into `Keyframe` list |
| `data/Physics/PhysicsConfig.cs` | New | Parses `Physics.cfg` scalars + `DRAG_*` + `LIFTING_SURFACE_CURVES` |
| `data/Scene/AtmosphereReader.cs` | New | Decodes per-body atmosphere block (docs/16), parallel to `CelestialBodyReader.cs` |
| `sim/Aero/StockAtmosphere.cs` | New | Real ideal-gas + curve-based atmosphere model |
| `sim/Aero/AtmosphereSource.cs` | New | `ExponentialAtmosphere`/`StockAtmosphere` union with a shared sample API |
| `data/Parts/DragCubeSet.cs` | New | Parses `PartDatabase.cfg` per-part drag cubes (docs/09 §1.5.1) |
| `sim/Aero/DragCubeSampler.cs` | New | `sample_drag_cube` pure evaluator |
| `sim/Aero/LiftingSurfaceSampler.cs` | New | `sample_lift` pure evaluator |
| `sim/Aero/DragForce.cs` | Modify | Atmosphere parameter becomes `AtmosphereSource` |
| `sim/Thermal/ThermalModel.cs` | Modify | Atmosphere parameter becomes `AtmosphereSource` |
| `sim/Config/BodyCatalogueConfig.cs` | Modify | Parse new atmosphere keys into `AtmosphereSource`; `BodyCatalogue.Atmospheres` retypes |
| `data/Scene/StockBodyConfigGenerator.cs` | Modify | Emit real atmosphere keys for the 5 decoded bodies |
| `tools/Headless/Program.cs` | Modify | `--atmosphere` uses real data; two new drag-cube/lift probe flags |
| `tests/Periapsis.Sim.Tests/AtmosphereAndDragTests.cs` | Modify | Extend for `AtmosphereSource`/`StockAtmosphere`/evaluators; keep existing placeholder coverage passing |
| `tests/Periapsis.Sim.Tests/HeadlessAtmosphereTests.cs` | Modify | Extend for the rewired `--atmosphere` and new probe flags |
| `docs/16-atmosphere-data.md` | Modify | Record the barometric-derivation assumption and reader implementation notes as a correction/addendum, in place, with reasoning (per `04-specification-standard.md`) |
| `docs/09-simulation-core.md` | Modify | Record the drag-cube/lifting-surface reader's face-polarity (Q5a) interim convention actually chosen |

## Implementation Order

1. **Curve evaluator** (`sim/Curves/`) — foundational, everything else depends on it. Unit-test
   against hand-built 2-field and 4-field fixtures with known interpolated values.
2. **Text-curve parsing** (`data/Config/CurveNode.cs`) and **`Physics.cfg` loader**
   (`data/Physics/PhysicsConfig.cs`) — needs the evaluator's `Keyframe` type but not the evaluator's
   math; needs one real `Physics.cfg` from the corpus to confirm `LIFTING_SURFACE_CURVES` nesting.
3. **Atmosphere reader + model** (`data/Scene/AtmosphereReader.cs`, `sim/Aero/StockAtmosphere.cs`,
   `sim/Aero/AtmosphereSource.cs`) — needs the evaluator (step 1) for the temperature curve.
4. **Pipeline wiring** (`sim/Config/BodyCatalogueConfig.cs`, `data/Scene/
   StockBodyConfigGenerator.cs`, `sim/Aero/DragForce.cs`, `sim/Thermal/ThermalModel.cs`) — needs
   step 3. This is the point where existing tests must still pass with the retyped
   `BodyCatalogue.Atmospheres` and the new `AtmosphereSource` parameter.
5. **Drag-cube and lifting-surface data + evaluators** (`data/Parts/DragCubeSet.cs`,
   `sim/Aero/DragCubeSampler.cs`, `sim/Aero/LiftingSurfaceSampler.cs`) — needs step 2's
   `PhysicsConfig` for the global curves/multipliers; independent of steps 3–4, could run in
   parallel with them.
6. **`tools/Headless` wiring** (rewired `--atmosphere`, two new probe flags) — needs steps 4 and 5.
7. **Test extension and corpus-wide validation** — run `AtmosphereReader` and `DragCubeSet` across
   the full install (all 17 bodies / all parts with a `PartDatabase.cfg` entry), report the
   denominator, not a sample.
8. **Spec corrections** (`docs/16-atmosphere-data.md`, `docs/09-simulation-core.md`) recording what
   was actually decided/implemented, in place, with the reasoning — required by the project's own
   provenance standard, not optional polish.

## Verification

**Functional tests**
- `AtmosphereReader` decodes all 5 atmosphere-bearing bodies with sea-level pressure matching
  `docs/16`'s cross-checked values exactly; the other 12 bodies (11 truly empty, plus `Sun` — see
  Current state) report no atmosphere block, not an error.
- `StockAtmosphere.SampleAltitude` at `h=0` returns the exact sea-level pressure/density for each of
  the 5 bodies; at the topmost temperature-curve keyframe's altitude, density is negligible
  (approaching the same "zero above top" behaviour `ExponentialAtmosphere` already has).
- `HermiteCurve` evaluated against hand-built fixtures (both 2-field and 4-field) matches
  independently-computed expected values at several sample points, including exactly at keyframes.
- `PhysicsConfig.Parse` against a real `Physics.cfg` from the corpus successfully reads all 7
  `dragMultiplier`-family scalars, all 7 `DRAG_*` curves, and all 4 `LIFTING_SURFACE_CURVES` sets
  with no parse failures.
- `DragCubeSet.Parse` against a real `PartDatabase.cfg` from the corpus: report parse-success count
  over total part entries (the acceptance-bar denominator this project always requires), and confirm
  the 24-numbers-per-cube arity check rejects anything else.
- `sample_drag_cube`/`sample_lift` produce a nonzero, direction-appropriate force for a hand-built
  fixture cube/curve-set at a known mach/density/direction.
- `tools/Headless --atmosphere` on Kerbin now reports real sea-level density (~1.225 kg/m³) instead
  of the old synthetic constant; the two new probe flags print a plausible force for a real part's
  drag cube.

**Regression tests**
- Existing `tests/Periapsis.Sim.Tests/AtmosphereAndDragTests.cs` and `HeadlessAtmosphereTests.cs`
  coverage of the `ExponentialAtmosphere` fallback path and `DragForce`'s flat `Cd·A` composition
  still passes unchanged in behaviour (only the parameter type changes, not the math, for bodies
  without decoded atmosphere data).
- `sim/Thermal` tests (wherever they live) still pass with `ThermalModel` taking `AtmosphereSource`
  instead of `ExponentialAtmosphere` — confirm `.Density` is read the same way for the fallback case.
- Vessel-editor/`.craft` tests (plans 017/018) are unaffected — this plan does not touch
  `sim/World/World.cs`, `AssemblyParts`, or anything editor-side.

**Corpus-wide acceptance**
- Per this project's standard, report "N of 17 bodies" for atmosphere decoding and "N of <total
  PartDatabase.cfg entries>" for drag-cube decoding — not a sample count.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| The scale-height falloff convention (not the temperature curve) drives density/pressure vs. altitude — an explicit choice, not confirmed stock behaviour (docs/16 Q1/Q4 unresolved, tracked as `Q-16-pressure-model`, P0) | Medium — reentry heating/ascent numbers could be off from true stock values even though sea-level density is now real | Document the convention prominently in `StockAtmosphere`'s own doc comment and in the `docs/16` correction; keep the falloff constant isolated in one place so a future resolution of `Q-16-pressure-model` (isothermal vs. temperature-derived — the second curve is now refuted as the answer, so it's one of these two or a pressure field elsewhere) is a local change, not a rewrite |
| The atmosphere-presence test changed after this plan's investigation (object size → both-curves-populated); an implementer working from stale context could reintroduce the old, now-disproven size heuristic | Low | Task doc Block 3 states the correct test explicitly and cites `Sun` as the counterexample |
| `LIFTING_SURFACE_CURVES` nested structure isn't established ahead of implementation | Low — could cost a false-start iteration | Task doc requires inspecting a real `Physics.cfg` before writing the parser, not guessing node names |
| Q5a (face polarity) affects which physical face a drag-cube reader thinks is "+" | Low for this plan's scope (evaluator is tested against self-consistent fixtures, not live vessel orientation yet) — matters more once per-part integration happens | Pick and document one interim convention (e.g. treat as unordered pairs per docs/09's own guidance); do not block on resolving Q5a |
| Retyping `BodyCatalogue.Atmospheres` and `ThermalModel`'s atmosphere parameter is a breaking API change for any other caller | Medium — could silently break a caller outside `sim/Aero`/`sim/Thermal`/`tools/Headless` that this plan didn't enumerate | Implementer greps for every `ExponentialAtmosphere` usage repo-wide before starting step 4, not just the ones named in this plan |
| No vessel attitude means the drag-cube/lift evaluators, though correct in isolation, don't change any live vessel's flight behaviour yet | Medium — could read as "atmosphere and drag" under-delivering on "drag" | Named explicitly as out of scope above and in Future Enhancements; real atmosphere alone is still a genuine, user-visible improvement to ascent/reentry numbers |
| 9/155 known stale-cache drag-cube entries and the 1/155 residual (docs/09 §1.5.1) | Low | Reader trusts `PartDatabase.cfg` literally per docs/09's own guidance; do not add silent "fixups" that aren't in the spec |

## Future Enhancements (optional)

1. Vessel attitude/orientation tracking in `sim/Physics` (a plan of its own), unlocking live per-
   part drag-cube + lifting-surface force composition on a flying/assembled vessel.
2. Resolve `Q-16-pressure-model` (isothermal vs. temperature-derived pressure — the in-game
   behavioral test, not yet run) and docs/16 Q1 (second curve's exact meaning: latitude vs. solar
   angle vs. something else over its fixed 0–90° domain — the second curve is now confirmed *not*
   to be a pressure source, so this is a separate, non-blocking question) — either could replace
   this plan's scale-height falloff convention with a confirmed model.
3. Resolve docs/09 Q5a (face polarity) and Q5b (drag-cube third-slot meaning).
4. Map a part's live animation/module state to a specific drag-cube variant label (gear retracted/
   extended, fairing deployed, control-surface deflection, etc.) — needs each module's own state,
   not examined here.
5. `sim/Thermal`'s own model upgrade to consume real pressure/temperature now available via
   `AtmosphereSource`, not just density.
6. Performance shaping for per-part drag-cube/lifting-surface evaluation at high part counts, once
   Future Enhancement 1 makes it a per-frame, per-part cost.

## Out of scope here

Vessel attitude/orientation tracking and live per-part force integration (see above — this is the
main scope boundary of this plan). Thermal's own model. Atmospheric flight *effects* (heat glow,
sonic boom visuals). Aerodynamic failure/breakup. Any body whose atmosphere hasn't been extracted
(none currently do among the 5 that have atmosphere at all — a modded/expansion body would fall
back, not block). Resolving docs/16 Q1 and docs/09 Q5a/Q5b outright (documented interim choices
ship instead).
