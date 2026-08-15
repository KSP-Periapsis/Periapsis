# 007 — Surface Character & Surface Gravity — Task

Read [`docs/plans/007-surface-character-and-gravity.md`](007-surface-character-and-gravity.md) for full
architectural context before starting. This doc is the implementation manifest; it does not repeat the
reasoning behind each decision.

**Follow existing conventions strictly.** In particular:

- `sim/` must have **zero references to `UnityEngine`**. Everything under "Sim blocks" below is plain
  C#, testable without Unity.
- Unity scripts referencing `sim`/`data` types only through their public API, same pattern as
  `DemoFreePlayHost.cs`, `SolarSystemCamera.cs`, `BodyRenderer.cs`.
- `unity/Assets/Periapsis/Scripts/` files use `#pragma warning disable CS8632` at the top (Unity doesn't
  enable nullable ref types project-wide) — copy the existing pattern from any script in that folder.
- **Never hand-edit `FreePlay.unity`.** All scene wiring goes through
  `unity/Assets/Periapsis/Editor/SceneBuilder.cs`'s `BuildFreePlayScene()` method, then re-run
  **Periapsis → Build Scenes** in the Editor.
- Input reads through the new Input System (`UnityEngine.InputSystem`, `Keyboard.current`,
  `Mouse.current`) — same as `SolarSystemCamera.cs` and `CameraFollow.cs`. Do not use the legacy
  `Input.GetKey` API.

Run `dotnet test Periapsis.sln` after each sim-layer block and `powershell -File
unity/sync-plugins.ps1` before opening the Unity Editor to pick up new sim/data code.

---

## Sim blocks (engine-agnostic, `sim/` and `tests/Periapsis.Sim.Tests/`)

### Block S1 — `sim/Frames/BodyFixedFrame.cs`

Read first: `sim/Frames/FrameId.cs`, `sim/Frames/CameraProjection.cs` (existing frame vocabulary and
style), `sim/Math/Vec3.cs` (the vector type to use — this project's own, not `System.Numerics`),
`data/Scene/BodyElevationSampler.cs` (the exact lat/lon convention to match — read the `SampleOne`
method's doc comment and body carefully).

Produce a static class with two pure functions:

- Body-fixed Cartesian `Vec3` → `(double latitudeRadians, double longitudeRadians, double radius)`.
  Latitude `+π/2` at the north pole, `−π/2` at the south pole. Longitude wraps at `±π`. Must be
  consistent with `u = lon/(2π) + 0.5`, `v = 0.5 − lat/π` (i.e., the same `(lat, lon)` this function
  returns for a given Cartesian point must sample the same texel `BodyElevationSampler` would sample
  for that point, once converted through its own `u`/`v` formula).
- `(latitudeRadians, longitudeRadians, radius)` → body-fixed Cartesian `Vec3`. Exact inverse of the
  above at matching radius.

No `BodyRecord` dependency needed here — this is pure spherical-coordinate math, radius is a plain
`double` parameter, not read from a body.

### Block S2 — `sim/Bodies/SurfaceQuery.cs`

Read first: `sim/Physics/PhysicsIntegrator.cs` (`Acceleration` method), `sim/Bodies/BodyRecord.cs`,
`data/Scene/BodyElevationSampler.cs` (`TryGetElevationMetres`), Block S1's output.

Two static functions:

- `GravityAcceleration(BodyRecord body, Vec3 bodyFixedPosition) → Vec3` — delegates to
  `PhysicsIntegrator.Acceleration(body.Mu, bodyFixedPosition, Vec3.Zero)`. Guard `body.Mu <= 0` the same
  way `CraftSpawn` does elsewhere in this codebase (throw `ArgumentException`, matching message style).
- `GroundRadius(BodyRecord body, BodyElevationSampler sampler, double latitudeRadians, double
  longitudeRadians) → double` — requires `body.EquatorialRadius` to be set (throw
  `ArgumentException` if null/≤0, matching `CraftSpawn.ToSurface`'s existing guard style); calls
  `sampler.TryGetElevationMetres(body.Id, latitudeRadians, longitudeRadians, out var elevation)` and
  returns `body.EquatorialRadius.Value + elevation` when it succeeds, else `body.EquatorialRadius.Value`
  unmodified.

### Block S3 — Tests

`tests/Periapsis.Sim.Tests/BodyFixedFrameTests.cs`:
- Round-trip Cartesian → lat/lon/radius → Cartesian for a spread of points: both poles, the equator at
  several longitudes, a point straddling the `±π` longitude seam, and at least one point at a non-unit
  radius. Assert agreement within a tight floating-point tolerance (look at existing tolerance constants
  in `tests/Periapsis.Sim.Tests/` for the project's usual epsilon, e.g. in orbit round-trip tests).
- A test that picks a specific `(lat, lon)`, converts to Cartesian, then re-derives `(lat, lon)` from
  that Cartesian and independently recomputes `BodyElevationSampler`'s `u`/`v` formula inline (or calls
  a small shared helper) to confirm the two conventions agree — this is the test plan §"Verification"
  calls "convention agreement," and it's the one most likely to catch a north/south or ±π sign flip.

`tests/Periapsis.Sim.Tests/SurfaceQueryTests.cs`:
- `GravityAcceleration` on a synthetic `BodyRecord` matches `PhysicsIntegrator.Acceleration` called
  directly with the same `mu`/position, for at least two different positions.
- `GroundRadius` against a synthetic `BodyElevationSampler` (there should already be a way to construct
  one from raw bindings for tests — check `tests/Periapsis.Data.Tests/BodyElevationSamplerTests.cs` for
  the pattern) returns `radius + elevation` when the body has a binding, and returns `radius` unchanged
  for a body id with no binding.

**Acceptance for the sim blocks:** `dotnet test Periapsis.sln` green, including the new test files, with
zero changes to any existing test's pass/fail status.

---

## Unity blocks (`unity/Assets/Periapsis/Scripts/Surface/`, new subfolder)

Read first: `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`, `SolarSystemCamera.cs`,
`DisplayScale.cs`, `BodyRenderer.cs` (especially its quadsphere-related fields:
`quadsphereSubdivisions`, `heightmapDistanceMultiplier`, and whatever internal method currently builds
the per-body `Quadsphere.MeshData`/`Mesh` — trace it from `UpdateBody`/`ApplyTextures` forward), and
`unity/Assets/Periapsis/Scripts/CameraFollow.cs` (structurally the closest existing precedent for
block U3 below, even though it's currently disabled).

### Block U1 — `Surface/SurfaceModeController.cs`

A `MonoBehaviour`, attached alongside `DemoFreePlayHost` (same GameObject, same pattern
`BodyRenderer`/`SolarSystemCamera`/`OrbitLineRenderer` already use — see
`DemoFreePlayHost.EnsureRenderer()` for how those get added).

Responsibilities:
- Watch `Keyboard.current` each frame for a toggle key (`gKey` — confirm nothing else in the scene
  already binds it; if it does, pick another free key and note the change).
- On toggle-in: resolve which body to stand on (focused body from `SolarSystemCamera.focusBodyId` if it
  has elevation data per `BodyElevationSampler.BodyMapNames`; otherwise the home body, id 5). Instantiate
  the character (Block U2) and the follow camera (Block U3). Disable `SolarSystemCamera`. Ensure the
  ground body's `Quadsphere` mesh has a `MeshCollider` (see Block U2's ground-collider note — this may
  belong here instead, whichever placement keeps `BodyRenderer` from needing to know about characters).
- On toggle-out: destroy the character and follow camera, re-enable `SolarSystemCamera`.
- Own the recentring "local origin" policy described in plan §3: each frame while active, compute the
  character's current body-fixed position (via Block S1, fed by the character's own tracked lat/lon/
  altitude) and use it as the origin that the character/camera/ground-mesh-instance render relative to,
  the same shape as `DisplayScale.GetBodyDisplayPosition`'s `(pos − origin)` pattern but at factor 1.

### Block U2 — `Surface/SurfaceCharacter.cs`

A `MonoBehaviour` on the spawned capsule GameObject (`GameObject.CreatePrimitive(PrimitiveType.Capsule)`
+ `AddComponent<CharacterController>()`, matching `PlaceholderRenderer`'s "primitive placeholder first"
style for the visual).

Responsibilities:
- Hold current body-fixed lat/lon/radius state (or equivalently a body-fixed `Vec3`; whichever is more
  convenient given Block S1's two functions — likely Cartesian internally, converting to lat/lon only
  when calling `SurfaceQuery.GroundRadius`).
- Each fixed update: compute local "up" as the normalized body-fixed position; rotate the character's
  transform so its up axis matches, keeping WASD-driven horizontal input in the resulting tangent plane
  (standard technique: build a rotation from `Quaternion.FromToRotation(transform.up, surfaceNormal) *
  transform.rotation`, or equivalent, applied before movement each step).
- Integrate a vertical (local-up) velocity component each fixed update using
  `SurfaceQuery.GravityAcceleration`'s magnitude (project the returned `Vec3` onto the local up axis, or
  simply use its magnitude since it points toward the body centre = negative local up by construction);
  feed the combined horizontal + vertical displacement into `CharacterController.Move`.
- WASD moves in the tangent plane relative to camera facing (read the camera's forward/right, project
  onto the tangent plane, normalize). Space adds an upward kick to the vertical velocity accumulator
  (only when `CharacterController.isGrounded`).
- **Ground collider**: the body's `Quadsphere` mesh needs a `MeshCollider` for `CharacterController` to
  rest on. Add this where it's cheapest to wire given how `BodyRenderer` currently builds/caches that
  mesh per body — either `BodyRenderer` gains a "give me a collider-bearing instance of this body's
  ground mesh" method that `SurfaceModeController` calls, or `SurfaceModeController`/`SurfaceCharacter`
  builds its own instance via `Quadsphere` + `QuadsphereMeshBuilder` directly (both are already public,
  engine-agnostic-generator + Unity-adapter, per `QuadsphereMeshBuilder.cs`'s existing doc comment) at
  real (non-exaggerated) scale, sized to `body.EquatorialRadius` rather than the display-scaled radius
  `BodyRenderer` uses for the orbital view. Prefer the second option unless it turns out to duplicate too
  much of `BodyRenderer`'s existing mesh-building code — use judgement, but do not modify
  `BodyRenderer`'s orbital-view mesh/material setup to accommodate this if avoidable, since that path is
  tested by the plan-006 visual verification and shouldn't regress.
- At spawn, use `SurfaceQuery.GroundRadius` once to place the character `controllerHeight/2` (or
  equivalent) above the terrain at the default spawn lat/lon, rather than guessing a height and letting
  it fall from far away.

### Block U3 — `Surface/SurfaceCameraFollow.cs`

A `MonoBehaviour` on a dedicated camera-holder GameObject (or repositioning `Camera.main` — check how
`SolarSystemCamera.ApplyTransform()` does it and follow the same approach: it moves `_camera.transform`
directly rather than its own GameObject, because that GameObject holds unrelated components — decide
based on what's simplest here since there's no equivalent constraint yet).

Responsibilities:
- Third-person orbit behind `SurfaceCharacter`: distance/pitch/yaw fields, mouse-right-drag to rotate
  (same input pattern as the disabled `CameraFollow.cs` — copy its `LateUpdate` structure), but computing
  "behind" relative to the character's rotated up-axis (Block U2) rather than assuming world +Y is up.
- `LookAt` the character's position (local-origin-relative, i.e., near the Unity origin per Block U1's
  recentring policy — the character is always near local (0,0,0) after recentring, similar to how the
  orbital camera always looks at (0,0,0) for the focused body).

### Block U4 — Wire into `SceneBuilder.cs`

Read `unity/Assets/Periapsis/Editor/SceneBuilder.cs`'s `BuildFreePlayScene()` method. Add
`SurfaceModeController` to the same GameObject that already gets `DemoFreePlayHost`,
`BodyRenderer`, `OrbitLineRenderer`, `SolarSystemCamera` (see `DemoFreePlayHost.EnsureRenderer()` for
the runtime-added set — `SceneBuilder` should add `SurfaceModeController` at scene-build time instead,
consistent with however the other four are currently declared: check whether `SceneBuilder` adds them
explicitly or relies on `EnsureRenderer()`'s runtime `AddComponent` calls, and match that choice rather
than introducing a third pattern). After editing, run **Periapsis → Build Scenes** in the Editor (or
note in the PR/handoff that the user must do so — do not attempt to invoke Editor menu commands from a
non-Editor context).

---

## Acceptance Criteria (checklist)

- [ ] `dotnet test Periapsis.sln` passes, including new `BodyFixedFrameTests` and `SurfaceQueryTests`,
      with no regressions in the existing 475 tests.
- [ ] `powershell -File unity/sync-plugins.ps1` succeeds with the new sim code included.
- [ ] Pressing `G` (or whatever key was actually chosen — update this doc and the plan if changed)
      while the solar-system camera is active spawns a capsule character standing on the home body's
      surface near (0°, 0°), not floating above or clipped into the terrain.
- [ ] The character does not fall through the terrain mesh.
- [ ] WASD moves the character across the surface; the character's up-axis visibly follows the local
      surface normal rather than staying fixed to world +Y.
- [ ] Space (if implemented) produces a jump arc that returns to the ground under gravity.
- [ ] Pressing the toggle key again despawns the character and restores `SolarSystemCamera` exactly
      where it was.
- [ ] Existing solar-system view, body LOD tiers (`System`/`Soi`/`Close`), and vessel rendering are
      unaffected when Surface mode is never entered (manual regression check in the Editor).
- [ ] `FreePlay.unity` was not hand-edited — all wiring went through `SceneBuilder.cs` + **Periapsis →
      Build Scenes**.

## Implementation Notes

- Keep `sim/` changes (Blocks S1–S2) completely free of `UnityEngine` — this is enforced by convention,
  not yet by CI, per docs/00 §1.5, so review your own diff for stray `using UnityEngine` before
  finishing.
- Match existing XML-doc comment density and style in whichever file you're closest to (`sim/` files
  are fairly dense with docs/09-section citations; Unity scripts cite plan numbers, e.g. "plan 006 §4",
  where a design choice traces to one — do the same for anything traceable to this plan, "plan 007").
- Reuse `Vec3` (`sim/Math/Vec3.cs`) and existing guard helpers (`Guard.ThrowIfNull`, seen throughout
  `sim/Vessel/CraftSpawn.cs`) rather than introducing new ones.
- Do not touch `data/Scene/BodyElevationSampler.cs` or `BodyHeightMapCatalog.cs` — they're complete for
  this plan's purposes; only read from them.
- Stop before committing. Per the project's standing workflow (`docs/plans/how-to-implement-a-plan.md`),
  the user reviews the full diff before anything is committed or merged.
