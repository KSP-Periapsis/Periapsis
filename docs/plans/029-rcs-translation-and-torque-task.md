# 029 — RCS translation and torque: implementation tasks

Read `docs/plans/029-rcs-translation-and-torque.md` for full architectural context.

## Context files to read first

- `data/Parts/RcsData.cs` — current RCS data model and parser
- `sim/Physics/FlightControls.cs` — `RcsThruster`, `TranslationForce`, `ControlTorque`
- `sim/Presentation/DemoFreePlaySession.cs` — `BuildRcsThrusters` (line ~2680), catalogue build (line ~1015)
- `data/Model/ModelExtract.cs` — `ObjectNode` transform hierarchy (Name, Position, Rotation, Children)
- `data/Model/MuReader.cs` — `.mu` file parser
- `sim/Physics/CraftAssembly.cs` — `AssemblyToBodyPosition` frame conversion (90° rotation about +X)

### Test files that construct `RcsThruster` or assert on RCS behavior

- `tests/Periapsis.Sim.Tests/RcsThrusterBuildTests.cs` — tests `BuildRcsThrusters` join
- `tests/Periapsis.Sim.Tests/RcsTranslationTests.cs` — 4 tests for `TranslationForce`
- `tests/Periapsis.Sim.Tests/ControlAuthorityTests.cs` — `ControlTorque` with RCS
- `tests/Periapsis.Sim.Tests/GimbalAuthorityTests.cs` — blend-order tests include RCS thrusters
- `tests/Periapsis.Sim.Tests/ForceSnapshotTests.cs` — torque component sum tests

## Block 1: Data layer — parse transform name and model path

**File:** `data/Parts/RcsData.cs`

Add two new fields to `RcsEntry`:
- `ThrusterTransformName` (string?) — from `thrusterTransformName` key in the ModuleRCSFX node
- `ModelPath` (string?) — from `model` key in the PART node

Parse both in `BuildByPartName`. The `model` key is on the PART node itself (not inside
the MODULE node). Access via `def.SourceNode.GetValues("model")`.

No behavior change yet — these fields are parsed but unused.

**Acceptance:**
- [ ] `RcsEntry` has `ThrusterTransformName` and `ModelPath` fields
- [ ] Both are parsed from config nodes in `BuildByPartName`
- [ ] Existing tests still pass (new fields are nullable, no breaking change)

## Block 2: Data layer — resolve directions from `.mu` models

**File:** `data/Parts/RcsData.cs`

Add a new static method `ResolveDirections`:
```
public static IReadOnlyDictionary<string, RcsEntry> ResolveDirections(
    IReadOnlyDictionary<string, RcsEntry> entries,
    string installRoot)
```

For each entry with both `ModelPath` and `ThrusterTransformName`:
1. Build the full `.mu` file path: `Path.Combine(installRoot, "GameData", modelPath + ".mu")`
   (the `model` key value may or may not include the `.mu` extension — handle both)
2. Read the file bytes and parse with `MuReader.Read`
3. Walk the `ObjectNode` hierarchy to find the named transform
4. Extract its world-space forward direction: accumulate rotations from root to the named
   transform, then rotate local +Z (or the transform's forward axis) by the accumulated rotation
5. If the named transform has children, collect all children's directions recursively
6. Store the directions in a new `Directions` field on `RcsEntry` (IReadOnlyList<Vec3>)

If the model file doesn't exist or the transform isn't found, leave `Directions` empty
(the caller falls back to omnidirectional behavior).

**Important:** The `.mu` coordinate system is left-handed (Unity convention). The sim uses
right-handed Vec3. Check `CraftAssembly.AssemblyToBodyPosition` for the conversion pattern
(X stays, Y stays, Z flips — or verify by reading the code).

**Acceptance:**
- [ ] `RcsEntry` has `Directions` field (IReadOnlyList<Vec3>)
- [ ] `ResolveDirections` loads `.mu` models and extracts transform directions
- [ ] Missing model or transform → empty directions (graceful fallback)
- [ ] Unit test with a known `.mu` file verifies correct direction extraction

## Block 3: Sim layer — add `Direction` to `RcsThruster`

**File:** `sim/Physics/FlightControls.cs`

Add `Direction` (Vec3) as a new field on `RcsThruster`. This is a body-frame unit vector
indicating the direction this thruster pushes. Zero vector = omnidirectional fallback.

**File:** `sim/Presentation/DemoFreePlaySession.cs`

Update `BuildRcsThrusters` to populate `Direction` from `RcsEntry.Directions`. If the entry
has multiple directions (multi-nozzle block), create one `RcsThruster` per direction, all
at the same `ComRelativePosition` but with different `Direction` values. If `Directions` is
empty, create one thruster with `Direction = Vec3.Zero` (fallback to omnidirectional).

**File:** `tests/Periapsis.Sim.Tests/FlightControlsTests.cs`

Update the `FourBlocks` helper and any other test that constructs `RcsThruster` directly.
Add the `Direction` parameter. For existing tests that don't care about direction, use
`Vec3.Zero` (omnidirectional fallback).

**Acceptance:**
- [ ] `RcsThruster` has `Direction` field
- [ ] `BuildRcsThrusters` populates it from `RcsEntry.Directions`
- [ ] All existing tests compile and pass with updated signatures
- [ ] `dotnet test` passes

## Block 4: Sim layer — rewrite `TranslationForce`

**File:** `sim/Physics/FlightControls.cs`

Rewrite `TranslationForce` to select thrusters by direction:

1. Compute the commanded unit vector from `controls.TranslateRight/Up/Forward`
2. For each thruster:
   - If `Direction` is zero (fallback): contribute to a pooled sum as before
   - If `Direction` is non-zero: compute `projection = dot(Direction, commandUnit)`
   - If `projection > 0`: thruster fires with strength `projection * duty`
   - If `projection <= 0`: thruster doesn't fire
3. Net body force = sum of (Direction * ThrustNewtons * projection * duty) for selected
   thrusters, plus pooled contribution from fallback thrusters
4. Mass flow = sum of (ThrustNewtons * projection * duty / (Isp * g0)) for selected thrusters

**Add translation→torque coupling:**
5. For each firing thruster with non-zero `ComRelativePosition`:
   - Force vector = Direction * ThrustNewtons * projection * duty
   - Torque = cross(ComRelativePosition, forceVector)
   - Accumulate into a net translation-coupled torque
6. Return this torque alongside the existing `RcsTranslationResult` (add a `CoupledTorque` field)

**Add per-thruster firing state output:**
7. Build a `double[]` (or similar) of per-thruster duty cycles, same length as the input
   thruster list. Each entry is 0.0 (not firing) to 1.0 (full blast). Add this as a
   `FiringThrusters` field on `RcsTranslationResult`.

**Acceptance:**
- [ ] Translation fires only directionally-appropriate thrusters
- [ ] Off-CoM translation produces measurable torque (testable)
- [ ] Omnidirectional fallback (zero direction) produces same results as before
- [ ] `FiringThrusters` output has correct length and duty values
- [ ] Unit test: +X command with +X and -X thrusters → only +X fires
- [ ] Unit test: off-CoM thruster firing produces non-zero coupled torque
- [ ] Unit test: firing state matches selection (correct indices non-zero)

## Block 5: Sim layer — update `ControlTorque`

**File:** `sim/Physics/FlightControls.cs`

Update the RCS capacity calculation in `ControlTorque`:

Currently (omnidirectional):
```
capPitch += f * sqrt(r.Y² + r.Z²)
```

New (directional):
```
// Torque axis = cross(r, direction). Capacity along body axis A = |dot(torqueAxis, A)| * thrust
var torqueAxis = Vec3.Cross(r, direction);
capPitch += f * Math.Abs(torqueAxis.X);  // pitch = rotation around X
capYaw += f * Math.Abs(torqueAxis.Y);    // yaw = rotation around Y
capRoll += f * Math.Abs(torqueAxis.Z);   // roll = rotation around Z
```

For thrusters with zero direction (fallback), use the current omnidirectional formula.

**Add rotation→translation coupling:**
After torque allocation, compute the residual force from all RCS thrusters that fired for
torque. Sum their force vectors (Direction * ThrustNewtons * duty) and return as a
`ResidualTranslationForce` field on `ControlTorqueResult`.

**Add per-thruster firing state output:**
Build a `double[]` of per-thruster duty cycles for the RCS thrusters that fired for torque.
Add as a `RcsFiringThrusters` field on `ControlTorqueResult`. Same shape as the translation
one: 0.0 = not firing, 1.0 = full blast.

**Acceptance:**
- [ ] RCS capacity uses directional formula for thrusters with non-zero direction
- [ ] Fallback thrusters (zero direction) use omnidirectional formula
- [ ] Rotation produces measurable residual translation (testable)
- [ ] `RcsFiringThrusters` output has correct length and duty values
- [ ] Unit test: opposing thruster pair for torque → non-zero residual if unbalanced
- [ ] Unit test: balanced opposing pair → zero residual
- [ ] Unit test: firing state matches torque selection

## Block 6: Integration — wire up `ResolveDirections` at catalogue build time

**File:** `sim/Presentation/DemoFreePlaySession.cs`

At line ~1025, after `rcsByPartName = Data.Parts.RcsData.BuildByPartName(catalogue.Parts)`:
1. Get the install root from `Environment.GetEnvironmentVariable(InstallRootEnvironmentVariable)`
2. If install root is available, call `RcsData.ResolveDirections(rcsByPartName, installRoot)`
3. Use the returned dictionary (with directions populated) for the rest of the session

**Acceptance:**
- [ ] `ResolveDirections` is called at catalogue build time when install root is available
- [ ] Missing install root → graceful fallback (directions remain empty)
- [ ] `dotnet test` passes

## Block 7: Tests

**File:** `tests/Periapsis.Sim.Tests/FlightControlsTests.cs`

Update existing RCS tests:
- `FourBlocks` helper: add `Direction` parameter to each `RcsThruster` construction
- Existing tests should use `Vec3.Zero` for direction (omnidirectional fallback) to verify
  backward compatibility

Add new tests:
- Directional selection: +X command with +X and -X thrusters → only +X fires
- Off-CoM coupling: thruster at (0, 1, 0) pushing +X → torque around Z
- Balanced torque pair: opposing thrusters at (0, 1, 0) and (0, -1, 0) pushing +X/-X → zero residual
- Unbalanced torque pair: opposing thrusters at (0, 1, 0) and (0, 0, 1) → non-zero residual

**File:** `tests/Periapsis.Data.Tests/RcsDataTests.cs`

Add tests:
- `ThrusterTransformName` and `ModelPath` are parsed from config
- `ResolveDirections` with a missing model returns empty directions (no exception)

**Acceptance:**
- [ ] All existing tests pass
- [ ] New tests cover directional selection, coupling terms, fallback behavior
- [ ] `dotnet test` passes

## Block 8: Presentation — RCS thruster smoke puffs

**Files:** `unity/Assets/**/*.cs` (new script), `sim/Presentation/DemoFreePlaySession.cs`

**IMPORTANT: Unity scripts must compile as C# 9.** No file-scoped namespaces, no `with` on
structs, no `global using`, no raw string literals.

After each physics step, the presentation layer has:
- The vessel's `RcsThruster` list (positions + directions in body frame)
- `FiringThrusters` from `TranslationForce` (per-thruster duty for translation)
- `RcsFiringThrusters` from `ControlTorque` (per-thruster duty for torque)

Combine both firing arrays (take the max per thruster — a thruster can fire for both
translation and torque simultaneously). For each thruster with combined duty > 0:
1. Compute world-space position: vessel position + orientation rotated ComRelativePosition
2. Compute world-space direction: orientation rotated Direction
3. Spawn a small, short-lived visual effect (smoke puff) at that position, oriented along
   that direction

The effect should be brief (0.2–0.5 seconds) and fade out. Implementation options:
- **Simplest:** Small colored sphere or line segment that fades over time. Use
  `Periapsis/DebugMarker` shader (ZWrite Off, ZTest Always) so it's visible through geometry.
- **Better:** A small `ParticleSystem` with a short burst, pooled and recycled.
- **Alternative:** A short `LineRenderer` segment in the thrust direction that fades.

The goal is visual verification during development — it should be immediately obvious
whether the correct thrusters are firing for a given command. Don't over-engineer; a
simple colored marker is sufficient for now.

**DemoFreePlaySession changes:** After the physics step computes translation and torque,
pass the combined firing state and thruster list to the smoke visualizer. The visualizer
is a new MonoBehaviour that reads this data each frame and manages its pooled effects.

**Acceptance:**
- [x] Smoke puffs appear at firing thruster positions in the live scene *(plan 150, harness `DescribeRcsPuffs`; exhaust drawn opposite the push)*
- [x] Puffs are oriented along the thrust direction *(plan 150, harness `DescribeRcsPuffs`; exhaust drawn opposite the push)*
- [x] Puffs fade out within ~0.5 seconds *(plan 150, harness `DescribeRcsPuffs`; exhaust drawn opposite the push)*
- [ ] Translation commands show correct thruster group firing
- [ ] Rotation commands show correct opposing pairs firing
- [ ] No visible performance impact (pooled, no per-frame allocation)

## Implementation notes

- **Coordinate frame:** The sim uses right-handed coordinates (X right, Y up, Z forward in
  body frame). The `.mu` format uses Unity's left-handed system. Check
  `CraftAssembly.AssemblyToBodyPosition` for the conversion pattern. The direction extracted
  from the `.mu` model must be converted to the sim's frame.
- **Thrust direction convention:** In the sim, a thruster's `Direction` is the direction it
  PUSHES (the direction of force), not the direction it EXHAUSTS (opposite). Verify which
  convention the `.mu` transform uses and flip if needed.
- **Performance:** `ResolveDirections` loads `.mu` files from disk. This is a one-time cost
  at catalogue build time (6 RCS parts). Cache the result; don't reload per step.
- **No allocation in hot path:** `TranslationForce` and `ControlTorque` run every physics
  step. Don't allocate lists or arrays inside these methods. Use stack-allocated or
  pre-allocated buffers if needed.
- **C# 9 for Unity scripts:** Block 8 touches `unity/Assets/**/*.cs`. These must compile as
  C# 9 — no file-scoped namespaces, no `with` on structs, no `global using`, no raw string
  literals. `sim/` and `data/` use `<LangVersion>latest</LangVersion>` and are fine.
- **DebugMarker shader:** The `Periapsis/DebugMarker` shader (`ZWrite Off`, `ZTest Always`)
  makes things visible through solid geometry. Its fragment returns `_Color` and ignores
  vertex colour — set colour on the material, not via `LineRenderer.startColor`/`endColor`.
