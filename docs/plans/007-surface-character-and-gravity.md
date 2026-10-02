# 007 — Surface Character & Surface Gravity

**Status: shipped (Milestone 1).** Gravity, ground collision, walking, turning, and camera all
confirmed working in the Editor. One known gap, not blocking: slope grip (§ Risk/Trade-offs, last
row) doesn't fully hold — the character still creeps on shallow inclines despite the
`grippedSlopeLimitDegrees` mitigation. Accepted as a follow-up, not re-attempted in this pass.

## Goal

Press a key and stand on the ground. A small on-foot character (a Kerbal-analog placeholder, not a
part) appears at a fixed point on the home body's surface, falls under gravity until it reaches the
terrain, and can be walked around with WASD relative to whichever way it's facing — on a sphere, so
"forward" and "down" both rotate as the character moves, rather than being fixed world axes. Press
the key again (or an explicit exit key) to leave the character where it stands and return to the
existing solar-system camera.

This is the first on-foot presence in the engine. Nothing here is a vessel, a part, or EVA-from-a-craft
— those all require vessel/flight state (docs/09 §3) that doesn't exist yet. This plan deliberately
scopes to the minimum that makes "stand and walk on a real, elevation-mapped planet" true, and leaves
"walk out of a landed craft" for later, once landed-vessel state exists (plan 006 Future Enhancement 8).

## Problem

Two things are missing, and the second only becomes visible once you try to build the first:

1. **No character exists.** `unity/Assets/Periapsis/Scripts/` has vessel and body renderers
   (`PlaceholderRenderer`, `PartVesselRenderer`, `BodyRenderer`) and camera controllers
   (`SolarSystemCamera`, the disabled `CameraFollow`), but nothing represents a person, and no input
   path spawns one.

2. **The existing display pipeline cannot hold a human-scale object.** `DisplayScale`/`WorldScale`
   (`unity/Assets/Periapsis/Scripts/DisplayScale.cs`) applies one global factor,
   `WorldScale.Factor = 1e-6`, to every body radius and every inter-body offset, uniformly, so that a
   whole solar system fits in a manageable Unity scene. At that factor the home body's ~600,000 m
   radius is 0.6 Unity units — and a 1.8 m character would be 1.8 **micro**-units, below float32's
   useful precision at that origin and, separately, meaningless to move a `CharacterController`
   through. `BodyRenderer`'s own `Close` tier already renders the focused body at true linear scale
   (× `Factor`) for exactly this reason — real scale, not exaggerated — but "true scale × 1e-6" is
   still the wrong regime for a person. Standing on the ground needs a **second, independent
   floating-origin frame** at effectively 1:1 scale, centred on the character, coexisting with (not
   replacing) the solar-system frame the orbital camera uses. This is precisely the "camera-local"
   frame docs/09 §1.1 already specifies in the abstract (`project(world_position_f64, camera_origin_f64)
   → render_position_f32`) — `DisplayScale.GetBodyDisplayPosition` is one concrete instance of that
   projection at `Factor = 1e-6`; Surface mode is a second instance of the same pattern at `Factor = 1`,
   not a new architectural idea.

Two things are *not* missing, and this plan leans on both rather than re-deriving them:

- **Gravity is already implemented**, correctly, for vessels: `sim/Physics/PhysicsIntegrator.cs`
  computes point-mass two-body acceleration `a = −μ r / |r|³` (docs/09 §2.2), engine-agnostic, no
  `UnityEngine` reference. A walking character needs the same formula evaluated near the surface —
  it does not need a second gravity theory.
- **Ground height is already implemented**: `data/Scene/BodyElevationSampler.cs`
  (`TryGetElevationMetres(bodyId, latitudeRadians, longitudeRadians, …)`) reads the plan-006 elevation
  maps and returns metres above/below the body's spherical radius, on the same body-fixed
  latitude/longitude convention the plan settled (`u = lon/2π + 0.5`, `v = 0.5 − lat/π`, row 0 = north
  pole). Nothing currently calls it — plan 006 shipped it for exactly this future consumer.

What genuinely doesn't exist yet, and this plan adds: a **Cartesian body-fixed position ↔
latitude/longitude conversion**. `BodyElevationSampler` takes lat/lon; nothing in `sim/` or `data/`
converts a 3D body-fixed position to lat/lon or back. `sim/Vessel/CraftSpawn.ToSurface` sidesteps this
entirely by hardcoding "the pad" at a fixed point on +X in a non-rotating body frame — a fine
simplification for a static pad, not reusable for a character that needs to be positioned by lat/lon
and to walk to arbitrary new lat/lon as it moves.

## Solution

Four pieces, in dependency order: a body-fixed frame helper (sim), a surface gravity/ground query
facade (sim, thin), a local floating-origin "Surface" scene (Unity), and the character controller
itself (Unity).

### 1. Body-fixed frame conversion — `sim/Frames/BodyFixedFrame.cs`

A small, pure, engine-agnostic helper next to `sim/Frames/FrameId.cs` and `sim/Frames/CameraProjection.cs`
(the existing frame vocabulary — `FrameId` already names `BodyFixed` as one of the project's frame
kinds). Two pure functions:

- **Body-fixed Cartesian → (latitude, longitude, radius)** — standard spherical conversion. Must use
  the *same* latitude/longitude sign and origin convention `BodyElevationSampler.SampleOne` already
  committed to (north pole at `lat = +π/2`, longitude wrapping at ±π, `u = lon/2π + 0.5`). Don't
  re-derive the convention — read it off `BodyElevationSampler` and match it, so a position round-trips
  through both without a silent seam or pole flip.
- **(latitude, longitude, radius) → body-fixed Cartesian** — the inverse, needed to place the character
  at a chosen lat/lon and to reconstruct a full 3D position after `BodyElevationSampler` returns a
  scalar elevation at that lat/lon.

This ignores body rotation for Milestone 1 — same simplification `CraftSpawn.ToSurface` already makes
("non-rotating body… this brief") and stated for the same reason: a rotating body-fixed frame needs
`BodyRecord.RotationAngleAt(t)` composed in, which is straightforward but adds nothing to the first
milestone's acceptance bar (a character standing on a body that doesn't visibly spin under them in a
short session). Record it as a known gap, not a silent omission — see Future Enhancements.

### 2. Surface gravity + ground query facade — `sim/Bodies/SurfaceQuery.cs`

Not a new gravity model — a thin, testable seam so Unity code calls one sim-owned function instead of
hand-assembling `μ`, radius, and the elevation sampler itself three different ways in three different
scripts.

- **`GravityAcceleration(BodyRecord body, Vec3 bodyFixedPosition) → Vec3`** — delegates straight to
  `PhysicsIntegrator.Acceleration(body.Mu, bodyFixedPosition, Vec3.Zero)`. Body-fixed and body-inertial
  share an origin (only orientation differs, and Milestone 1 ignores rotation per §1), so the existing
  vessel-gravity formula is correct here unmodified — this function exists for call-site clarity and a
  single future home for rotation, not because the maths differs.
- **`GroundRadius(BodyRecord body, BodyElevationSampler sampler, double latitudeRadians, double
  longitudeRadians) → double`** — `body.EquatorialRadius + elevation` when the sampler has data for
  this body, else `body.EquatorialRadius` unmodified (the same "no map → smooth sphere" fallback plan
  006 §5 already documents for `TryGetElevationMetres`).

Both functions are pure, unit-testable against synthetic bodies exactly like the rest of `sim/`'s test
suite (`tests/Periapsis.Sim.Tests/`) — no Unity, no I/O.

### 3. A local, 1:1-scale "Surface" frame — Unity, new `Surface/` subfolder

A second display pipeline, parallel to `DisplayScale`/`WorldScale`, active only while a character
exists:

- **Entry.** A new `SurfaceModeController` (attached alongside `DemoFreePlayHost`) watches for a
  toggle key (`G` — unused by `SolarSystemCamera`'s existing bindings: WASD/arrows aim, Q/E or Page
  Up/Down zoom, Tab/`[`/`]` cycle focus, `0` follow vessel, mouse right-drag/scroll/double-click). On
  press, if not already in Surface mode: pick the focused body if it has an elevation map (fall back to
  the home body, id 5, if the focus is the Sun or a mapless body — same "no map" bodies plan 006 §1's
  table lists, e.g. Minmus/Gilly, are simply not landable in Milestone 1), spawn the character at a
  **fixed default lat/lon (0, 0)** — not the vessel's position; tying spawn to "wherever the active
  vessel is standing" needs landed-vessel state that doesn't exist yet (plan 006 Future Enhancement 8)
  — and disable `SolarSystemCamera` in favour of a new `SurfaceCameraFollow`.
- **Exit.** Press `G` again (or `Esc`, matching `SettingsUI`'s existing pause-menu convention, if that
  doesn't conflict — check at implementation time): despawn the character, re-enable
  `SolarSystemCamera`. The character's lat/lon is simply forgotten — no persistence across the
  toggle in Milestone 1 (see Future Enhancements).
- **Local origin.** While active, the Surface scene's origin is the *character's* body-fixed position
  (recomputed each frame as the character moves, the same "recentre near the tracked object" policy
  `DisplayScale`/`SolarSystemCamera` already use for the solar-system view, just at a different scale
  and a different tracked object). Nearby geometry — the ground patch, the character, the camera — is
  positioned in Unity-local coordinates as `(bodyFixedPos − originBodyFixedPos)`, unscaled (factor 1),
  narrowed to float32 only at that final subtraction, exactly the docs/09 §1.1 projection contract.
- **Ground visual.** Reuse the *existing* per-body `Quadsphere` mesh (`data/Geometry/Quadsphere.cs`,
  already built and already vertex-displaced by plan 006 Milestone 2) rather than inventing a second
  terrain representation. At Surface-mode scale the far side of that mesh is enormous and irrelevant;
  Milestone 1 does not need a cropped/streamed near-patch — render the same quadsphere the orbital
  camera would show at `Close` tier, just re-centred on the character instead of the focus point, and
  let frustum culling do the rest. A dedicated near-field terrain patch (LOD'd, streamed) is exactly
  the "Milestone 3: quadsphere LOD" work docs/00 §4.1 already named as future, separate work — this
  plan does not start it.
- **Sky / rest of system.** Out of scope for Milestone 1 to hide or replace — leaving the existing
  skybox/starfield visible is acceptable; a distant-body backdrop is a future enhancement, not a
  blocker to "stand and walk."

### 4. The character — Unity, `Surface/SurfaceCharacter.cs`

- **Representation.** A capsule primitive (`GameObject.CreatePrimitive(PrimitiveType.Capsule)`) with a
  Unity `CharacterController` component — the same "placeholder first" precedent
  `PlaceholderRenderer` set for vessels before real part meshes existed. No rig, no animation.
- **Orientation.** The character's local "up" is the radial unit vector at its current body-fixed
  position (from §1's conversion), not world +Y — standard "planetary character controller" technique:
  each frame, rotate the character's transform so its up axis matches the surface normal, keeping
  forward/right in the tangent plane, then feed WASD input to `CharacterController.Move` in that
  rotated local space. `Move` receives a `Vector3`; the rotation is what makes "forward" mean "along
  the ground where I'm standing" rather than "along world Z."
- **Gravity + fall.** Each fixed update: read `SurfaceQuery.GravityAcceleration` at the character's
  current body-fixed position, integrate a vertical (local-up-axis) velocity component, and feed it
  into the same `CharacterController.Move` call as a downward offset — `CharacterController`'s own
  built-in `isGrounded`/collision response handles the "stop at the ground" part once the ground
  collider (below) is present, the same way it would for any Unity platformer character; no custom
  integrator is needed beyond accumulating that one velocity component, and it should use
  `SurfaceQuery.GravityAcceleration`'s magnitude rather than a hardcoded Unity-style constant, so a
  future body with a different `μ`/radius (the Mun, say) does not require a second tuned value.
- **Ground contact.** The quadsphere mesh from §3 already carries real (displaced) geometry, so add a
  `MeshCollider` to it and let `CharacterController` collide with that directly — this is simpler and
  more consistent than a second, separate elevation-sampler-driven ground plane, and it means the
  character's feet agree with what the player visually sees, by construction. `SurfaceQuery.GroundRadius`
  (§2) is used once, at spawn, to place the character a controller-height above the terrain rather than
  guessing a start height; after that, collision (not the sampler) governs standing height each frame.
- **Movement input.** WASD (already free — `SolarSystemCamera`'s WASD only runs while that component is
  enabled, and it's disabled in Surface mode) drives horizontal movement in the tangent plane relative
  to camera facing; an optional jump (Space) adds an upward kick to the same vertical-velocity
  accumulator described above. Movement speed and jump height are tuning constants, not decoded values
  — there is nothing to decode here; this is original gameplay feel, same status as every UI/control
  decision docs/10 §1.6 already treats as this project's own design.
- **Camera.** `SurfaceCameraFollow` — a third-person follow, structurally similar to the existing
  (disabled) `CameraFollow.cs`: orbits behind the character at a fixed distance/pitch, mouse-drag to
  look around, but tracking the character's rotated up-axis rather than assuming world +Y — the same
  "up isn't always +Y" adjustment the character itself needs.

## What this plan does not attempt

- **Walking out of a landed vessel.** No vessel is "landed" in any sense `sim/` currently tracks
  (`sit = LANDED` is a save-file token per docs/09 §1.3, not sim state yet). The character spawns
  standing on the ground directly, independent of any vessel. Reuniting the two is future work once
  landed-vessel state exists.
- **Body rotation under the character's feet.** Per §1, Milestone 1 uses a non-rotating body-fixed
  frame, same simplification already accepted for the surface pad in `CraftSpawn.ToSurface`.
- **A dedicated near-field terrain LOD/streaming system.** Reuses the existing whole-body quadsphere
  mesh (§3). docs/00 §4.1's "Milestone 3: quadsphere LOD" remains separate, larger, future work.
- **Persistence.** The character's position is not saved to `FLIGHTSTATE` (`sim/Save/FlightSave.cs`) or
  anything else. Leaving Surface mode forgets where the character was standing.
- **Any inventory, EVA report, science, or other Kerbal-specific gameplay system.** This is locomotion
  only — pure sandbox, consistent with `docs/plans/old-SANDBOX.md`'s existing "no missions/career/science" boundary,
  which this plan does not reopen or violate; it adds a new *kind* of free-play object, not a new
  game-progression system.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Frames/BodyFixedFrame.cs` | New | Cartesian ↔ lat/lon conversion, matching `BodyElevationSampler`'s existing convention |
| `sim/Bodies/SurfaceQuery.cs` | New | Thin facade: gravity accel at a body-fixed position: ground radius from the elevation sampler |
| `tests/Periapsis.Sim.Tests/BodyFixedFrameTests.cs` | New | Round-trip Cartesian→lat/lon→Cartesian; convention agreement with `BodyElevationSampler` |
| `tests/Periapsis.Sim.Tests/SurfaceQueryTests.cs` | New | Gravity magnitude matches `PhysicsIntegrator.Acceleration`; ground radius matches sampler + fallback |
| `unity/Assets/Periapsis/Scripts/Surface/SurfaceModeController.cs` | New | Toggle key, spawn/despawn, camera swap, local-origin recentring |
| `unity/Assets/Periapsis/Scripts/Surface/SurfaceCharacter.cs` | New | `CharacterController`-driven capsule: orientation-to-surface-normal, gravity fall, WASD/jump input |
| `unity/Assets/Periapsis/Scripts/Surface/SurfaceCameraFollow.cs` | New | Third-person camera tracking the character's rotated up-axis |
| `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` | Modify | Expose or reuse the per-body `Quadsphere` mesh/collider for a body not currently focused (Surface mode's ground body may differ from the orbital camera's focus) |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Wire `SurfaceModeController` into `BuildFreePlayScene()` — scenes are code-generated, never hand-edited (`unity/README.md`) |
| `docs/00-project-plan.md` | Modify | Record this work under §4 Presentation once shipped, with the milestone boundary stated (no landed-vessel tie-in yet) |

## Implementation Order

1. `BodyFixedFrame` + unit tests — pure maths, no dependents yet, cheapest thing to get exactly right
   (a sign error here silently teleports the character to the wrong hemisphere).
2. `SurfaceQuery` + unit tests — thin wrapper over already-tested pieces (`PhysicsIntegrator`,
   `BodyElevationSampler`), so tests here mostly confirm wiring, not new maths.
3. `SurfaceModeController` — toggle key, spawn/despawn skeleton, camera swap (no movement yet — verify
   the character appears standing roughly at the right place before adding motion).
4. `SurfaceCharacter` — orientation-to-normal, gravity fall, `MeshCollider` on the ground quadsphere,
   `CharacterController` collision. Verify the character actually stops at the terrain rather than
   falling through or floating.
5. WASD movement + jump.
6. `SurfaceCameraFollow`.
7. Wire into `SceneBuilder.BuildFreePlayScene()`.

## Verification

### Data-layer tests (automatable, no Unity)

- `BodyFixedFrame`: Cartesian→(lat,lon,radius)→Cartesian round-trips within floating-point tolerance
  for a spread of synthetic positions including both poles and the ±π longitude seam.
- `BodyFixedFrame`'s convention agrees with `BodyElevationSampler.SampleOne`'s: a position with known
  lat/lon fed through both paths samples the same texel.
- `SurfaceQuery.GravityAcceleration` matches `PhysicsIntegrator.Acceleration(mu, pos, Vec3.Zero)`
  exactly (it's a direct delegation — the test exists to catch a future refactor breaking that).
- `SurfaceQuery.GroundRadius` matches `body.EquatorialRadius + BodyElevationSampler` output for a
  mapped body, and falls back to `body.EquatorialRadius` unmodified for an unmapped one.

### Manual / visual tests (Unity Editor — per this project's own stated limits on delegating visual
verification)

1. Press `G` while focused on the home body: character appears standing on the ground near (0°, 0°),
   not floating, not clipped into the terrain.
2. Character does not fall through the mesh — `CharacterController` + `MeshCollider` agree.
3. WASD moves the character across the surface; the character's "forward" stays tangent to the ground
   as it crosses varied terrain (a hill, if the home body's elevation map has one nearby).
4. The character's "up" visibly follows the surface normal — most noticeable by walking far enough that
   the local horizon tilts relative to the starting orientation (only pronounced at low subdivision
   counts / a small enough body; document what was actually observable at implementation time).
5. Jump (if implemented in Milestone 1) arcs and returns under the same gravity used for orbital
   mechanics — a sanity check, not a numeric acceptance bar (no independent home-body surface-gravity
   observation exists yet to compare against).
6. Press `G` again: character despawns, `SolarSystemCamera` view returns exactly where it left off.
7. Regression: existing solar-system view, body LOD tiers, and vessel rendering are all unaffected when
   Surface mode is never entered.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| **Two coexisting floating-origin frames** (solar-system `DisplayScale` at 1e-6, Surface at 1) is new architectural surface, not a copy of existing code. | Medium | Both are concrete instances of the same docs/09 §1.1 projection contract already specified; Surface mode's controller and the solar-system camera are mutually exclusive (one disables the other), so there is no frame in which both must agree on one origin simultaneously. |
| **Elevation formula is known-incomplete** (plan 006 §4 — home body peak reads ~3,500 m high against a publicly known >6,700 m peak). A character standing near the real peak will stand on ground that reads lower/smoother than the original game's. | Low for this plan | Inherited, not introduced. Already flagged in plan 006 as expected and permanent pending further decoding/observation; this plan's acceptance is "stands on the elevation-mapped surface," not "matches the original's altimeter." |
| **Whole-body quadsphere mesh as the Surface-mode ground**, with no near-field LOD, may be too coarse up close (visible faceting at human scale, `quadsphereSubdivisions` currently tuned for orbital `Close`-tier viewing, not nose-to-ground). | Medium | Named explicitly, not hidden: acceptable roughness for Milestone 1; a dedicated near-field terrain patch is docs/00 §4.1's separate future "Milestone 3" work, not started here. `quadsphereSubdivisions` can be tuned per-body if Milestone 1 reveals it matters before Milestone 3 lands. |
| **Body rotation ignored.** A character standing still, if rotation were later added, would need to be re-anchored to the rotating frame, which touches this plan's `BodyFixedFrame` assumption. | Low | Explicit, bounded, and matches existing `CraftSpawn.ToSurface` precedent — not a new gap this plan introduces alone. |
| **`CharacterController` colliding with a `MeshCollider`** built from a fairly high-vertex-count generated mesh (up to 147,456 verts at `quadsphereSubdivisions = 64`) may be expensive to build/update per body. | Low–Medium | Ground mesh + collider are only built for the one body the character is currently standing on, lazily, the same "generate on first approach" policy `BodyRenderer` already uses for the visual quadsphere (plan 006 Milestone 2) — reuse that policy rather than building colliders for every mapped body up front. |
| **Default fixed spawn lat/lon (0,0)** may land in ocean/lowlands or an awkward slope depending on the home body's actual terrain at that coordinate. | Low | Cosmetic; adjust the constant once observed in the Editor. Not a correctness concern. |
| **Slope grip doesn't fully hold** — `SurfaceCharacter` cancels the tangential component of `_fallVelocity` against the collision normal when the slope is within `grippedSlopeLimitDegrees` (45°), but confirmed-in-Editor testing still shows creep on shallow inclines. Root cause not yet found: candidates include `OnControllerColliderHit` reporting a normal from a different collision than the one the grip check assumes (it can fire from either of `FixedUpdate`'s two `Move()` calls, or from a stale contact a step behind), the two-`Move()`-call split itself reintroducing a small uncancelled slide between the horizontal and vertical calls, or the per-step correction simply not being strong enough against the accumulated velocity before the next `isGrounded` reset. | Accepted for Milestone 1 — explicitly deprioritised by the user rather than silently left broken. Not re-derived in this pass; see Future Enhancements. |

## Future Enhancements

1. **Spawn at the active vessel's position** once landed-vessel state exists in `sim/` (plan 006 Future
   Enhancement 8 is the same prerequisite) — "get out and walk around" from a landed craft, rather than
   a fixed default lat/lon.
2. **Body rotation** in `BodyFixedFrame`, composing `BodyRecord.RotationAngleAt(t)` so a standing
   character's ground track is consistent with a spinning body over long sessions.
3. **Persist character position** across Surface-mode toggles, and eventually into `FlightSave`.
4. **Near-field terrain LOD** (docs/00 §4.1 Milestone 3) — once it exists, Surface mode should consume
   it instead of the whole-body quadsphere for both visual detail and collider cost.
5. **Calibrate jump/fall feel against the plan-006 elevation scale** once a docs/11 behavioural
   observation settles the texel→metres gap (plan 006 §4 Future Enhancement 1) — today's gravity is
   correct; today's *terrain heights* are a known underestimate, so a jump that clears a real ridge here
   may not need to in the original.
6. **Distant-body backdrop while in Surface mode** (hide or fade the solar-system scene rather than
   leaving it as-is behind the skybox).
7. **Multiple simultaneous characters / crew** — out of scope; this plan is one on-foot presence, proving
   the mechanism.
8. **Fix slope grip properly** (Risk/Trade-offs, last row). A likely more robust redesign: instead of
   filtering `_fallVelocity` post hoc against a possibly-stale `OnControllerColliderHit` normal, probe
   the ground directly under the character each step (a short downward raycast/spherecast against the
   known ground collider, same technique `SurfaceModeController.SpawnCharacter`'s spawn probe already
   uses) to get a same-frame, unambiguous normal, and consider whether the two-`Move()`-call split
   (added to fix the earlier "walking doesn't work" bug) needs its own explicit slide cancellation
   between the two calls rather than only before them.
