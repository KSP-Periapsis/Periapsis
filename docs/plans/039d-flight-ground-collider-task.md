# 039d-flight-ground-collider — Task

Read `docs/plans/039-rover-driving.md` first, particularly "Where the physics lives, and why" (the
raycast-for-contact-only design and why a pure sim-side heightfield normal was rejected) and milestone
039d's own description. **This milestone is Unity-only** (`unity/Assets/Periapsis/Scripts/`) — it does
not change `sim/` or `data/`, and nothing in `sim/` may come to depend on it; this collider is a contact
oracle for wheel raycasts, never a `Rigidbody` host. No code in this doc is prescriptive — read the
actual files. **Stop before committing.**

## Context to read first

- `unity/Assets/Periapsis/Scripts/Surface/SurfaceModeController.cs:327` (`BuildGround`) in full — the
  one existing precedent for a real terrain `MeshCollider` in this project. Read `:29`–`:34`'s remarks
  on why a fixed local origin was chosen (transform continuity for `CharacterController`) and `:418`
  (`MeshCollider` construction, non-convex), `:423` (`Physics.SyncTransforms()`), `:410` (the PhysX
  ±1e6 bound warning). This milestone's collider is the same idea at a much smaller radius, rebuilding
  as the vessel moves rather than staying fixed for a whole walking session.
- `:146`/`:150` (`SimToUnity`/`UnityToSim`) — the Z-up↔Y-up conversion pair this milestone's raycasts
  must use consistently.
- `:130`–`:134` (`OriginBodyFixed`) — how the existing fixed origin is chosen once at spawn; this
  milestone needs an analogous origin that *can* move (recentring as the vessel travels), which
  `SurfaceCharacter`'s continuity concern does not have to solve for a wheeled vessel the same way, but
  the recentring itself must still not introduce a visible jump — see Block 3.
- `unity/Assets/Periapsis/Scripts/BodyRenderer.cs:1312` (`EnsurePatch`) and `sim/Presentation/
  CloseUpFactor.cs` — read these to understand *why* the existing flight terrain is unusable for
  physics (render-only, rescales continuously under `WorldScale.Factor`). This milestone's ground mesh
  is a **separate** mesh built at true metre scale and pinned at Factor 1, not a repurposing of
  `EnsurePatch`'s patches.
- `unity/README.md` — "Scale policy", "Physics timestep rule", and "Scenes are code-generated" sections.
  This collider is built procedurally at runtime, not authored in a `.unity` scene file, so the
  code-generation rule doesn't block it, but the scale-policy section is directly relevant.
- `docs/plans/012-surface-landing.md:15`–`:17` — the ADR-level decision this milestone narrowly
  reopens. Re-read it and keep the reopening scoped exactly as `039`'s Risk table describes: this
  collider exists for wheel-contact raycasts only, never as a general flight-physics floor.

## Block 1 — Ground mesh generation at true scale

Build a mesh (reusing whatever elevation/quadsphere generation code `SurfaceModeController.BuildGround`
already has factored out, if any is reusable without dragging in walking-specific concerns) covering a
small radius around the active grounded vessel, at `baseRadius`/`displacementScale` matching true metre
scale — not `BodyRenderer`'s `0.5`. Attach a non-convex `MeshCollider`, call
`Physics.SyncTransforms()` after building, and add the same PhysX ±1e6 bound check
`SurfaceModeController.cs:410` already has, since this mesh sits at a different scale/position than that
one and could hit the same bound differently.

## Block 2 — Fixed-local-origin frame, pinned at Factor 1

The collider's GameObject lives in a local frame with its own origin, exactly like `OriginBodyFixed`,
but chosen relative to the *driving* vessel rather than a one-time spawn point, and explicitly
independent of `WorldScale.Factor` — this frame does not rescale as the camera zooms, because a
`MeshCollider` a vehicle is resting on cannot rescale under it without the vehicle either sinking into
or floating above it. Reconcile this with however the rest of the flight scene's Factor-driven rendering
positions the vessel itself (`PartVesselRenderer.cs:1166`, `PoseRoot`) — the vessel's *visual* root
still follows Factor; only this collider's frame is exempted.

## Block 3 — Recentring without a bump

When the vessel approaches the edge of the currently-built patch, rebuild/recentre it. This must not
introduce a position discontinuity — verify (in-Editor, this cannot be a headless test) that recentring
does not move the collider surface under the vehicle in a way that would be felt as a jolt. Consider
building a patch large enough that recentring is infrequent, rather than optimising patch size
aggressively.

## Block 4 — Raycast interface for wheel contact

Expose a simple query (raycast down from each wheel's expected position, or whatever shape 039b's
suspension model actually wants as input) returning hit point and normal in the sim-side body-fixed
frame (via `UnityToSim`), for 039c to call once this milestone lands. This is the one new coupling
point between Unity and `sim/` this plan introduces — keep it a thin, one-directional query, not a
channel either side depends on beyond that.

## Block 5 — Cross-check against 039a

Add a small in-Editor or Play-mode check (not necessarily an automated test, since this is inherently
Unity-side) comparing this collider's raycast normal against 039a's sim-side finite-difference slope
query at several corpus locations, including at least one visibly sloped one. Record the agreement
(or disagreement, and by how much) in the plan — this is the cross-check the plan's Risk table commits
to, and it is what keeps the two normal sources from silently diverging later.

## Done when

- [ ] The collider builds at true scale, pinned at Factor 1, independent of camera zoom.
- [ ] Recentring is verified in-Editor not to produce a felt discontinuity.
- [ ] Block 5's cross-check numbers are recorded in `docs/plans/039-rover-driving.md`.
- [ ] No `sim/`/`data/` file changed; `dotnet test` for those projects is unaffected (still green,
  still no Editor dependency).
- [ ] `docs/plans/039-rover-driving.md` has 039d ticked.

Then **stop and report, with a screenshot or description of what was seen in-Editor.** Do not commit.
