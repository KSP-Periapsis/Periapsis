# 019-atmosphere-and-drag-task.md — Implementation task

Read `docs/plans/019-atmosphere-and-drag.md` for full architectural context before starting. This
task doc assumes you've read it. Implement all blocks below. Follow existing conventions strictly
(readonly record structs for value types, static classes for pure functions/parsers, XML doc
comments on public members with confidence/provenance notes where the plan's own doc comments do,
`Guard.ThrowIfNull` for null checks, invariant-culture number parsing). **Stop before committing.**

Reminder from `CLAUDE.md`: this is Activity A (clean-room specs/engine). Do not read
`unity-merged/`, `decompiled/`, or `RECONSTRUCTION-NOTES.md`. Everything you need is in `sim/`,
`data/`, `docs/`, `format-docs/`, and the reference install under `Kerbal Space Program/` (read-only
corpus — never modify it, never hardcode its path; take it as a CLI/parameter argument the way
existing tools do).

Background reading before you start:
- `docs/16-atmosphere-data.md` — exact byte layout for the per-body atmosphere block.
- `docs/09-simulation-core.md` §1.4 (Physics.cfg scalars/curves), §1.5/§1.5.1 (drag-cube layout),
  §2.5/§2.6 (atmosphere sampling / aero force dimensional skeleton).
- `docs/01-config-container-format.md` §6 (curve node text format — 2-field vs 4-field).
- `data/Scene/CelestialBodyReader.cs` and `data/Scene/SerializedFile.cs` — the existing pattern for
  reading `MonoBehaviour`/`CelestialBody` objects out of the Unity asset file; your atmosphere
  reader reuses the same enumeration and offset-group split.
- `sim/Config/BodyCatalogueConfig.cs` and `data/Scene/StockBodyConfigGenerator.cs` — the existing
  extraction→config→sim pipeline you're extending, not replacing.
- `data/Parts/PartDefinition.cs` — the existing pattern for parsing a stock `.cfg` node type through
  `data/Config/ConfigParser.cs`; your `Physics.cfg` and `PartDatabase.cfg` readers follow the same
  discipline.
- `sim/Aero/AtmosphereSample.cs`, `ExponentialAtmosphere.cs`, `AeroProfile.cs`, `DragForce.cs` — the
  placeholder types you're extending/rewiring.
- `sim/Thermal/ThermalModel.cs` — the one existing downstream consumer whose call shape must keep
  compiling and behaving sensibly.
- `tools/Headless/Program.cs` — find the existing `--atmosphere` handling (search for
  `useAtmosphere`) and the surrounding CLI argument-parsing convention for adding new flags.
- `tests/Periapsis.Sim.Tests/AtmosphereAndDragTests.cs` and `HeadlessAtmosphereTests.cs` — existing
  coverage that must keep passing.

## Implementation blocks

### Block 1 — Shared curve evaluator (`sim/Curves/`)

New folder, namespace `Periapsis.Sim.Curves`.

- `Keyframe.cs`: a readonly record struct with time, value, in-tangent, out-tangent (and whatever
  else the evaluator needs — e.g. a flag distinguishing "tangent explicitly given" vs "infer it"
  for the 2-field case, per docs/01 §6). Source-agnostic — this type doesn't know about `ConfigNode`
  or `SerializedFile`.
- `HermiteCurve.cs`: evaluator over an ordered `IReadOnlyList<Keyframe>`. Implement both the 4-field
  explicit-tangent case and the 2-field implicit-tangent case (docs/01 §6 specifies the tangent-
  inference rule — read it carefully, this is the part most likely to be subtly wrong). Handle
  before-first/after-last time by clamping to the boundary keyframe's value (matches how
  `ExponentialAtmosphere` already clamps outside its own range). Evaluate exactly at a keyframe's
  time by returning that keyframe's value exactly (no floating-point drift).

Unit tests: hand-build a small 2-field curve and a small 4-field curve with known expected values at
several interior points (including exactly at a keyframe and outside the range on both ends);
compute expected interpolated values independently (e.g. by hand or a reference formula in the test
itself) rather than asserting against whatever the evaluator produces.

### Block 2 — Text-curve parsing and `Physics.cfg` loader

- `data/Config/CurveNode.cs` (namespace `Periapsis.Data.Config`): parse a `ConfigNode`'s `key =
  ...` pairs (docs/01 §6 text format) into `IReadOnlyList<Periapsis.Sim.Curves.Keyframe>`. This
  file lives in `data/Config` alongside `ConfigParser`/`ConfigElement` since it's a format-level
  concern, even though it depends on the `Keyframe` type from `sim/Curves`.
- `data/Physics/PhysicsConfig.cs` (new folder `data/Physics/`, namespace `Periapsis.Data.Physics`):
  parse `Physics.cfg` via `ConfigParser.ParseFile`/`Parse`. **Before writing this, open a real
  `Physics.cfg` from the reference install** (search under `Kerbal Space Program/` for it) and
  confirm the exact node nesting for `LIFTING_SURFACE_CURVES`'s four named sets and how each set's
  sub-curves are keyed — docs/09 §1.4.3 names the four sets but doesn't give you the nested key
  shape, don't guess it from the plan text. Produce a typed record with:
  - The aero scalar fields named in docs/09 §1.4.1 (`dragMultiplier`, `dragCubeMultiplier`,
    `angularDragMultiplier`, `liftMultiplier`, `liftDragMultiplier`, `bodyLiftMultiplier`,
    `partRBMassMin`).
  - The seven `DRAG_*` curves (docs/09 §1.4.2), each as a `HermiteCurve`-ready keyframe list via
    `CurveNode`.
  - The four `LIFTING_SURFACE_CURVES` sets (docs/09 §1.4.3), whatever internal shape the real file
    turns out to have.

Unit test: parse a real `Physics.cfg` (or a trimmed fixture copied from one, if the full file is
inconveniently large) and assert every scalar and every named curve/set parses with no failures.

### Block 3 — Real atmosphere reader and model

- `data/Scene/AtmosphereReader.cs` (namespace `Periapsis.Data.Scene`): parallel to
  `CelestialBodyReader.cs`. Reuse its object enumeration (same `MonoBehaviour`/`CelestialBody`
  scriptId, same Group A/B split) and read the atmosphere block per docs/16 draft 2's exact offsets
  (relative to each body's already-known object start): sea-level pressure, mean molar mass,
  adiabatic index, the six leading `int32`s (store raw, don't interpret), the temperature
  `AnimationCurve` (28-byte Unity `Keyframe` structs — note doubles here are 4-byte-aligned, not
  8-byte-aligned, per docs/16's explicit warning), `atmosphereDepth`, and then read (but only store
  raw, do not interpret) the second `AnimationCurve`'s keyframes so the reader stays byte-consistent
  for whatever comes after.

  **Presence test — read this carefully, it changed between draft 1 and draft 2 of docs/16:** a
  body "has atmosphere data" (for this plan's purposes) when **both curves are populated** — the
  temperature curve's keyframe count `N`>0 *and* the second curve's keyframe count `N2`>1 (Unity's
  empty-curve default is a single `(time=0,value=0)` keyframe, i.e. `N2`==1 means empty). Do **not**
  use total object size as the test — `Sun` is a 17,712-byte object (well above the ~1,250-byte
  "empty" range) with a genuinely populated temperature curve but a default second curve, and is
  *not* one of the 5 atmosphere-bearing bodies for this plan's purposes. The both-curves-populated
  test correctly yields exactly Kerbin/Eve/Duna/Laythe/Jool and excludes `Sun`. Return `null`/no
  entry for every body that fails this test (11 truly-empty bodies plus `Sun`) — not an error
  condition.

  The second curve is now known (docs/16 draft 2 §5, corpus-wide, all 5 bodies) to be **not** a
  pressure curve (refuted — no consistent relationship to sea-level pressure) and **not** keyed by
  altitude in metres (refuted — all 5 end at exactly `time=90` regardless of `atmosphereDepth`); it's
  narrowed to a temperature-bias curve over a fixed 0–90° domain (latitude or solar angle, `[H]`,
  undecided). Still read and store it raw for byte-consistency; do not attempt to interpret it or
  use it anywhere in `StockAtmosphere` (Block 3 below already doesn't).
- `sim/Aero/StockAtmosphere.cs` (namespace `Periapsis.Sim.Aero`): the physical model. Constructed
  from `AtmosphereReader`'s output. **Do not use the temperature curve's shape to drive
  pressure/density at altitude** — whether stock physics does that at all is unconfirmed (docs/16
  §5/§6 Q1/Q4; the user flagged, and the spec itself already notes, that the decoded curve may be a
  science-instrument-only reading, and the still-undecoded second curve is an explicit candidate for
  "the real pressure curve"). Instead:
  - Compute sea-level density once via the ideal gas law from sea-level pressure, the decoded molar
    mass, and the temperature curve's single altitude-zero keyframe (T0 — a confirmed, ISA-matching
    value; this is a single-point unit conversion, not a claim about altitude behaviour).
  - Compute a scale height from a documented, explicit, temperature-independent convention based
    only on the decoded `atmosphereDepth` (e.g. the altitude at which density is, by convention,
    some small fixed fraction — such as 1/1000 — of sea-level density; pick one, name the fraction
    as a named constant, and document in the type's own doc comment that this is a design choice,
    not decoded stock behaviour).
  - Build an internal `ExponentialAtmosphere` (reuse the existing type as-is) from that real
    sea-level density and derived scale height — this is what actually answers `SampleAltitude`/
    `SampleRadialDistance` for density, and (by the same isothermal proportionality) pressure.
  - Separately expose `Temperature(altitude)` via `HermiteCurve` evaluating the decoded curve
    (converting each 28-byte `Keyframe`'s 4-byte-aligned floats to the shared curve type) — this is
    real, ISA-matching data and safe to expose, but it is **not** wired into the density/pressure
    computation above. Its purpose is Block 5's Mach-number/speed-of-sound need (`c = √(γRT/M)`),
    which is a genuinely separate physics use from "does temperature shape the pressure profile."
  Above `atmosphereDepth`, density/pressure go to zero (matching `ExponentialAtmosphere`'s existing
  "zero above top" behaviour, inherited for free by reusing it internally).
- `sim/Aero/AtmosphereSource.cs`: a readonly record struct/union holding either an
  `ExponentialAtmosphere` or a `StockAtmosphere` (not both), with a `Sample`-shaped API matching
  what `ExponentialAtmosphere` already exposes (`SampleAltitude`/`SampleRadialDistance` or
  equivalent) so callers don't need a type switch. When wrapping a `StockAtmosphere`, populate
  `AtmosphereSample.Pressure`/`.Temperature` (currently always `null` from the synthetic model).

Unit tests: for each of the 5 atmosphere-bearing bodies, sea-level density/pressure exactly matches
docs/16's cross-checked figures; density is ~0 at/above the decoded `atmosphereDepth`; a body
without atmosphere data produces no `StockAtmosphere` entry (falls back cleanly, doesn't throw).

### Block 4 — Wire the real atmosphere into the existing pipeline

- `data/Scene/StockBodyConfigGenerator.cs`: for the 5 bodies in the existing
  `AtmosphereTopMetresByName` table, also emit sea-level pressure, molar mass, adiabatic index, and
  the temperature curve (serialise as the same generic curve-key text format `CurveNode` parses) as
  new `BODY` keys, alongside the existing `atmTop` line. Keep the existing `atmTop`-only behaviour
  for any body that isn't one of the 5 (there shouldn't be any today, but don't assume it can't
  happen).
- `sim/Config/BodyCatalogueConfig.cs`: extend `FromNode` to recognise the new keys and build an
  `AtmosphereSource` wrapping a `StockAtmosphere` when present. Keep the existing
  `atmRho0`/`atmScaleHeight`/`atmTop` three-scalar path working (wrap it in an `AtmosphereSource`
  around `ExponentialAtmosphere` instead of returning the bare type) — existing hand-authored
  fixtures and tests that use those three keys must keep working unchanged. `BodyCatalogue`'s
  `Atmospheres` property retypes from `IReadOnlyDictionary<int, ExponentialAtmosphere>` to
  `IReadOnlyDictionary<int, AtmosphereSource>`.
- `sim/Aero/DragForce.cs`: `Acceleration`'s atmosphere parameter changes from
  `ExponentialAtmosphere` to `AtmosphereSource`. The force math itself (flat `Cd·A`, no drag-cube)
  is unchanged in this block — only the density source changes.
- `sim/Thermal/ThermalModel.cs`: `ComputePowers`/`Step` atmosphere parameter changes from
  `ExponentialAtmosphere?` to `AtmosphereSource?`. Same principle — only the density source changes,
  the thermal math itself is untouched (out of scope per the plan).
- **Before finishing this block, grep the whole repo for every other usage of
  `ExponentialAtmosphere`** as a parameter/return type (not just the files named above) and update
  each call site — the plan flags this as a real risk of an incomplete sweep.

Unit/integration tests: existing `AtmosphereAndDragTests.cs` coverage of the synthetic-atmosphere
path still passes with the retyped signatures; add a case exercising the real `StockAtmosphere` path
end to end (generate config text via `StockBodyConfigGenerator`, parse it back via
`BodyCatalogueConfig`, confirm the round-tripped values match the source `AtmosphereReader` output).

### Block 5 — Drag-cube and lifting-surface data + evaluators

- `data/Parts/DragCubeSet.cs` (namespace `Periapsis.Data.Parts`): parse `PartDatabase.cfg` via
  `ConfigParser`. **Before writing this, open a real `PartDatabase.cfg` from the reference install**
  and confirm how `cube = <label>,<24 numbers>` lines are nested (which node holds them, how the
  owning part is identified) — docs/09 §1.5.1 decodes the 24-number payload but the task doc does
  not know the file's outer node structure; find out from the corpus, don't guess. Reject any
  `cube =` line that doesn't have exactly 24 comma-separated numbers after the label (per docs/09's
  explicit loader guidance). Produce a `DragCube` record: three axis pairs
  (`(area, coefficient, length)` × 2 per axis, kept as an unordered pair per axis — see Q5a note
  below), `Centre` (Vec3), `Extent` (Vec3). Produce a per-part `PartDragCubes` (or similar) mapping
  label string → `DragCube`.
- `sim/Aero/DragCubeSampler.cs`: implement `sample_drag_cube(cube, v_dir_part_frame, mach, density,
  physicsConfig) → (force, torque)` per docs/09 §1.5's abstract signature. Use the `DRAG_TIP`/
  `SURFACE`/`TAIL`/`MULTIPLIER`/`CD`/`CD_POWER`/`PSEUDOREYNOLDS` curves and `dragMultiplier`/
  `dragCubeMultiplier` scalars from `PhysicsConfig` (Block 2). Document, in the file's own doc
  comment, the interim convention chosen for which face of each axis pair is treated as "+" (docs/09
  Q5a is open — pick one, document it, don't present it as confirmed).
- `sim/Aero/LiftingSurfaceSampler.cs`: implement `sample_lift(curveSet, angleOfAttack, mach, density,
  area, physicsConfig) → (lift, inducedDrag)` per docs/09 §1.5, using one of `PhysicsConfig`'s four
  `LIFTING_SURFACE_CURVES` sets and the `liftMultiplier`/`liftDragMultiplier`/`bodyLiftMultiplier`
  scalars.

Unit tests: hand-build a small fixture `DragCube` and a small fixture curve set; assert
`sample_drag_cube`/`sample_lift` produce forces in the expected direction (opposing velocity for
drag, perpendicular for lift) and a sane magnitude at a couple of mach/density combinations. Then
run `DragCubeSet` across every `cube =` line in the real `PartDatabase.cfg` and report "N parsed of
M total lines" — the corpus-wide denominator this project's standard requires, not a sample.

### Block 6 — `tools/Headless` wiring

- Rewire the existing `--atmosphere` handling (search `Program.cs` for `useAtmosphere`) to build an
  `AtmosphereSource` — real `StockAtmosphere` for a body that has one (via the now-extended
  `BodyCatalogue`/`BodyCatalogueConfig` pipeline), `ExponentialAtmosphere` fallback otherwise —
  instead of requiring the hand-authored `atmRho0`/`atmScaleHeight`/`atmTop` triple. Keep the
  existing help text accurate; update it if the requirement it describes changes.
- Add two new diagnostic flags (fit the naming/argument-parsing style already used by
  `--atmosphere`/other flags in this file) that each print a `sample_drag_cube`/`sample_lift`
  evaluation result given an explicit part name + label (or curve-set name) + direction + mach +
  density supplied on the command line — no vessel or attitude needed. These read `PartDatabase.cfg`
  and `Physics.cfg` from the same install path other flags already take as an argument.

Update `tests/Periapsis.Sim.Tests/HeadlessAtmosphereTests.cs` for the rewired `--atmosphere` and add
coverage for the two new flags.

### Block 7 — Spec corrections

Per the project's own provenance standard (`format-docs/04-specification-standard.md` mirrored
process — corrections go in place, with the reason), update, in `docs/16-atmosphere-data.md`:
record the barometric-derivation assumption actually implemented for pressure-at-altitude (Block 3),
noting it's an assumption pending Q1's resolution, not confirmed stock behaviour. Update, in
`docs/09-simulation-core.md` §1.5.1: record the face-polarity (Q5a) interim convention actually
chosen in `DragCubeSet`/`DragCubeSampler`, and the confirmed `LIFTING_SURFACE_CURVES`/
`PartDatabase.cfg` outer node shapes discovered in Blocks 2 and 5.

## Acceptance criteria

- [ ] `sim/Curves/HermiteCurve.cs` evaluates both 2-field and 4-field fixtures correctly, including
      exactly-at-keyframe and outside-range cases.
- [ ] `data/Physics/PhysicsConfig.cs` parses a real `Physics.cfg` with zero scalar/curve parse
      failures.
- [ ] `data/Scene/AtmosphereReader.cs` decodes all 5 atmosphere-bearing bodies with sea-level
      pressure exactly matching docs/16's cross-checked values; the other 12 bodies (the 11 truly
      empty plus `Sun`, per the both-curves-populated presence test) produce no atmosphere entry
      without error.
- [ ] `sim/Aero/StockAtmosphere.cs` sea-level density/pressure match docs/16 exactly for all 5
      bodies; density is ~0 at/above `atmosphereDepth`; the scale-height convention is a named
      constant with a doc comment stating it's a design choice, not decoded stock behaviour.
- [ ] `StockAtmosphere.Temperature(altitude)` matches docs/16 §3.2's table exactly at each keyframe
      altitude, and is not consulted anywhere in the density/pressure computation.
- [ ] `BodyCatalogue.Atmospheres` is retyped to `AtmosphereSource` and every existing repo-wide
      `ExponentialAtmosphere` call site (found by grep, not assumed) compiles and passes its tests.
- [ ] `sim/Aero/DragForce.cs` and `sim/Thermal/ThermalModel.cs` compile against `AtmosphereSource`
      with no behaviour change for the synthetic-atmosphere fallback path.
- [ ] `data/Parts/DragCubeSet.cs` parses `PartDatabase.cfg` corpus-wide; report "N of M" `cube =`
      lines parsed.
- [ ] `sim/Aero/DragCubeSampler.cs` and `LiftingSurfaceSampler.cs` produce direction-correct,
      sane-magnitude forces against hand-built fixtures.
- [ ] `tools/Headless --atmosphere` reports real Kerbin sea-level density (~1.225 kg/m³); the two
      new probe flags produce plausible output for a real part/curve set.
- [ ] All existing tests in `AtmosphereAndDragTests.cs` and `HeadlessAtmosphereTests.cs` still pass.
- [ ] `docs/16-atmosphere-data.md` and `docs/09-simulation-core.md` updated in place with the
      decisions actually made, with reasoning — not silently patched.
- [ ] No file under `format-docs/`, `unity/`, or `unity-merged/` touched by this task (this plan's
      changes are entirely `sim/`, `data/`, `tools/Headless/`, `tests/`, and the two `docs/` specs
      named above; per `CLAUDE.md`, since this touches `sim/`/`data/`, run
      `unity/sync-plugins.ps1` after implementation completes even though `unity/` itself isn't
      edited).
