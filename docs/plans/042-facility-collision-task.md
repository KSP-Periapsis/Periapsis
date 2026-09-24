# 042-facility-collision-task.md — Implementation task

Read `docs/plans/042-facility-collision.md` for full architectural context, including why the obvious
approaches (Unity collision events, a vessel `Rigidbody`, sim-side narrow phase) are ruled out. Do not
re-derive those decisions; this document assumes them.

**Stop before committing.** Follow `docs/plans/how-to-implement-a-plan.md` Stage 3.

---

## Context to read first

| File | Why |
|---|---|
| `unity/Assets/Periapsis/Scripts/FlightGroundCollider.cs` | **The template.** A true-scale, invisible, never-rescaled collider built for queries only, with a body-fixed sim-coordinate seam. Copy its shape and its discipline about frames. Note its warning about winding order and backface culling. |
| `sim/Physics/VesselActivationRanges.cs` | `ResolveSphereCollision` — the existing sphere-separation-plus-restitution response, and the model for the new one (this one has an infinite-mass partner). |
| `sim/Presentation/DemoFreePlaySession.cs`, `ApplySurfaceHold` and its neighbours | Where ground/pad contact is decided today: the landed/crashed latches, `LandSpeedThresholdMetresPerSecond`, `PinToRadius`, `PinToPad`, `ApplyWheelDriving`, `TryContactRadius`. New response goes alongside this, not inside it. |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityModelBuilder.cs` | Where the visual hierarchy and its picking colliders are built (`:105-117`). **Leave those colliders in place.** |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` | Progressive build, `_siteRoot`, `FitWorldScale` (`:865-900`), `DestroySite`. |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/InteractiveMarker.cs` (`:24-31`, `:471-500`) | The shared pointer `RaycastAll` that must be masked. |
| `sim/Math/Vec3.cs`, `sim/Frames/BodyFixedFrame.cs` | The frame conversions the seam depends on. |
| `docs/02-mu-model-container.md` §5, §8.7, §8.8 | The `.mu` collider chunk vocabulary: tag 25 (wrapper + embedded mesh, decoded), tags 23/26/27/28 (sizes known, payloads skipped). Note §8.7's collision reading is `[P]`, with its own counter-evidence stated. |
| `docs/17-ksc-facility-data.md` §8.3 | The facility collider census: 425 `MeshCollider`, 173 `BoxCollider`, 73 `CapsuleCollider`, and the 13 `MeshFilter`-without-`MeshRenderer` nodes. |
| `data/Model/MuMeshExtractor.cs` (`:262`, `:296`), `data/Model/ModelExtract.cs` | Where tag 25 is read into the same list as tag 7, and where the flag has to live. |
| `data/Scene/FacilityModelExtractor.cs` (`:322-345`) | The `hasMeshRenderer` filter that drops collider-only nodes. |
| `docs/07-architecture-decisions.md` ADR-002 | No `UnityEngine` reference may enter `sim/`. Enforced by CI, not convention. |
| `unity/README.md` | Unity scripts are **C# 9**. No `with` on structs, no file-scoped namespaces, no raw strings, no `global using`. `sim/`/`data/` may use modern C#. |

---

## Block 0 — Diagnostic — **DONE, 2026-09-22. Do not repeat.**

Measured live in the editor; full numbers in the plan's `## Problem`. Summary, because it changes what you
are building:

- `WorldScale.Factor == 1` in flight and in the hub (`SolarSystemCamera.cs:220-238`). The scale premise
  that justified a parallel collider tree **measured false**, and that tree is withdrawn.
- **Real cause: all 210 scene colliders are on layer 0 and nothing masks them.** An unmasked
  `Physics.Raycast` from the vessel returns its own hull, `COL3 @ 0.008 m`, and never reaches the
  building. Casting itself is healthy — the VAB is hit at 1157.776 m, a 3 m `SphereCast` leads the ray by
  exactly 3 m.
- `Physics.queriesHitBackfaces` is `False` and irrelevant. `Physics.OverlapSphere` **does** return
  non-convex `MeshCollider`s.
- Authored-vs-scene collider census taken; the built facilities are the **highest** tier prefabs, and
  **66% of their authored collision is `BoxCollider`/`CapsuleCollider`** that this project cannot yet
  read. Hence Decision 1's hybrid geometry source.

Your first block is Block 1.

---

## Block 1 — `data/` collision provenance (both formats)

**Files:** `data/Model/ModelExtract.cs`, `data/Model/MuMeshExtractor.cs`,
`data/Scene/FacilityModelExtractor.cs`, `unity/Assets/Periapsis/Scripts/PartLoader.cs`, plus tests under
`tests/Periapsis.Data.Tests/`.

**Responsibility.** Stop discarding a distinction the formats already make.

1. **`.mu` parts.** `MeshData` gains a provenance flag (collision vs render). `MuMeshExtractor` sets it:
   tag 25 → collision, tag 7 → render. **Byte consumption must not change** — both chunks are already read
   in full; this records which one it came from. Every existing extraction test must pass unedited, and
   that is the acceptance test for "unchanged".

2. **`PartLoader`** routes by the flag instead of matching `COL`/`collider` in the node name (`:388`).
   **Keep the name match as a fallback** for this milestone rather than deleting it, log when it fires,
   and report the rate across the stock catalogue. A node that the flag calls render but the name calls
   collider is the interesting case — it is the practical test of `02` §8.7's `[P]`, and the number goes
   in the report whichever way it comes out.

3. **Facility scenes.** `FacilityModelExtractor` stops dropping `GameObject`s that have a `MeshFilter` but
   no `MeshRenderer` (`:322-345`) — that filter is correct for *drawing* and wrong for *collision*, so the
   node is emitted flagged as collision rather than excluded. Separately, record per node whether a
   `MeshCollider` component (classId 64) is present, so the builder can attach colliders only where the
   original did.

**Do not** attempt to decode `MeshCollider`/`BoxCollider`/`CapsuleCollider` payloads, or `.mu` tags
23/26/27/28. Those are specification milestones for the workshop, with a corpus-wide acceptance bar, and
they are deliberately out of scope — see the plan's Decision 1. Component *presence* is all this block
reads.

**Acceptance criteria**
- [ ] Byte consumption over the `.mu` corpus is unchanged; existing extraction tests pass with no edits.
- [ ] A part with known collision geometry reports its collision and render meshes separately, tested on
      real corpus files.
- [ ] Facility collider-only nodes survive extraction, flagged, and do not appear as drawn geometry — no
      new z-fighting, which is the exact failure `FacilityModelExtractor.cs:322-326` documents as the
      reason the filter exists.
- [ ] `MeshCollider` presence is recorded per node and the count matches `17` §8.3's census for at least
      one tier prefab. Report the fraction.
- [ ] `PartLoader`'s name-match fallback rate is logged and reported as a number over the stock catalogue.
- [ ] Parts load and render exactly as before.

---

## Block 2 — `sim/` response maths and vessel shape

**Files:** `sim/Physics/ObstacleContact.cs` (new), `sim/Physics/VesselCollisionShape.cs` (new),
`tests/Periapsis.Sim.Tests/ObstacleContactTests.cs` (new),
`tests/Periapsis.Sim.Tests/VesselCollisionShapeTests.cs` (new).

**Responsibility.** Two pure, Unity-free pieces:

1. A **contact record** type and a resolution function. The record carries, all in body-fixed sim metres:
   the contact point, the unit contact normal (pointing *out of* the obstacle), and the overlap depth. The
   resolution function takes vessel state plus a contact and returns corrected state plus a classification
   (`resting` / `crashed` / `nothing happened`).

   Rules, in order:
   - Separating (`v · n ≥ 0`): no-op on both position and velocity. Return "nothing happened".
   - Otherwise: move position out along `n` by the overlap; remove the normal component of velocity,
     reflecting with restitution `VesselActivationRanges.Restitution`; keep the tangential component
     untouched.
   - Classification uses the **same** threshold symbol the ground path uses
     (`LandSpeedThresholdMetresPerSecond`) applied to the closing speed along `n` — do not introduce a
     second constant. Above it: crashed. Below it, with `n` within a tolerance of local up: resting.

2. A **vessel shape** derivation producing a small list of (centre in vessel-body metres, radius) spheres
   covering the craft, by the plan's Decision 3 precedence chain — bounds of the part's own Block 1-flagged
   collision meshes first, its visual bounds second, and a single `VesselActivationRanges.CollisionRadius`
   sphere last. One code path with a precedence chain, not three paths. Report which level was used, so a
   craft sitting on the bounding-sphere fallback is visible rather than inferred.

**Acceptance criteria**
- [ ] Separating contact leaves position and velocity bit-identical.
- [ ] Closing contact removes exactly the normal component; the tangential component is unchanged to
      double precision.
- [ ] Kinetic energy after resolution is never greater than before — asserted as an inequality on
      independently computed energies, **not** by recomputing the resolution's own expression.
- [ ] Crash/rest classification flips exactly at `LandSpeedThresholdMetresPerSecond`, and the test
      references that symbol rather than a literal.
- [ ] Sphere coverage: for a real multi-part assembly, every part's position offset by its own extent lies
      inside the union of the returned spheres. Assert against the part data, not against the derivation.
- [ ] Empty/degenerate assembly yields exactly one sphere of `CollisionRadius`.
- [ ] A part with flagged collision meshes derives its spheres from those, not from its visual bounds —
      asserted on a real part whose two bounds differ.
- [ ] No `UnityEngine` reference anywhere in `sim/`.

---

## Block 3 — The session seam

**File:** `sim/Presentation/DemoFreePlaySession.cs`.

**Responsibility.** Two public members and one call site.

- A read: the active vessel's collision spheres, **in body-fixed (rotating) sim metres**, for the current
  pose. This is what Unity sweeps.
- A write: accept zero or more reported contacts plus a readiness flag, and apply Block 1's resolution to
  the active vessel. When readiness is false, do nothing at all — "not built yet" is not "no obstacle".
- Apply within the step, **after** the surface hold and **before** the flight state is committed to the
  world.

**Frame contract — state it in the XML doc comment on both members and do not deviate.** Everything
crossing this seam is body-fixed and in metres. `PhysicsState` holds position and velocity in *inertial*
axes, so conversion happens here, at the boundary, via `BodyFixedFrame.FromInertial` / `ToInertial` with
the body's rotation angle at the current universal time — exactly as `ApplyWheelDriving` and
`TryContactRadius` already do.

**Acceptance criteria**
- [ ] A lateral contact correction survives the following frame's `PinToRadius` (which sets magnitude and
      preserves direction). Prove it with a headless test in `tools/Headless`, not by inspection.
- [ ] Contacts reported while the readiness flag is false change nothing.
- [ ] The pad launch path is untouched: `SpawnedOnPad`, `_standingOnPadDeck`, `TryContactRadius` and
      `PinToPad` behave exactly as before when no facility contact is reported. Existing pad and ascent
      tests stay green with no edits.
- [ ] `ApplyWheelDriving` still runs for a grounded-and-wheeled vessel; facility contact composes with it
      rather than replacing it.

---

## Block 4 — `FacilityCollisionBuilder` (Unity)

**File:** `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityCollisionBuilder.cs` (new), plus
`SpaceCenterController.cs` and `TagManager.asset`.

**Responsibility.** Put facility collision geometry on one named layer. **This is not a duplicate
hierarchy** — an earlier draft called for one and it is withdrawn (see Block 0). Per node:

- Block 1 flags an authored collision mesh, or records a `MeshCollider` on the node → build the collision
  collider from that mesh (sibling `MeshFilter`'s mesh; a `[P]` assumption, note it at the call site).
- The node's authored collider is a `BoxCollider`/`CapsuleCollider` we cannot read → **fallback**: a
  collider on a dedicated child using the visual mesh. A dedicated child, not the visual node itself, so
  picking and collision stay independently maskable.
- Neither → no collision collider.

- Its root transform is set once and **never rescaled** — it must not be a child of `_siteRoot`, which
  `SpaceCenterController.LateUpdate` refits to `WorldScale.Factor` every frame. Read
  `FlightGroundCollider`'s class remarks on why this matters.
- **Share `Mesh` assets** with the visual hierarchy rather than converting geometry a second time.
- One named Unity layer, added to `TagManager.asset`. Look it up by name at runtime
  (`Navball.cs:1034` shows the pattern). Slots 3 and 6–29 are free; 30 and 31 are taken.
- No `MeshRenderer`, no materials, no visible presence of any kind.
- Built **lazily**: only when a vessel is actually near the site in flight mode. Torn down in
  `DestroySite` alongside the visual site.
- Progressive, under the same kind of millisecond budget `036d` uses, and **exposing readiness** — a
  per-region or whole-tree "this is complete" fact the probe can read. Readiness is a deliverable of this
  block, not an afterthought.

**Acceptance criteria**
- [ ] Every collision collider is on the named layer; **nothing else in the scene is** (baseline: today
      all 210 are on layer 0).
- [ ] Nothing added is visible in the game view or the scene view's rendered mode.
- [ ] Per-facility coverage is logged as authored-mesh vs fallback and reproduces the measured
      distribution: VAB 6/68 authored-mesh, R&D 29/57, pad 12/82, hangar 8/56, tracking station 23/23.
      Report it. A builder attaching colliders by the wrong rule will not reproduce this.
- [ ] The 171 existing visual colliders remain in place and on their current layer — marker picking
      depends on them.
- [ ] `DestroySite` leaves no orphaned collision objects.
- [ ] Hub → flight frame time does not regress measurably. Report the measurement.

---

## Block 5 — Mask the pointer raycast

**File:** `unity/Assets/Periapsis/Scripts/SpaceCenter/InteractiveMarker.cs`.

**Responsibility.** The shared per-frame `Physics.RaycastAll` (`:498`) must exclude the new layer. Do this
in the same change as Block 4, not after — between the two, hub picking is broken. It currently casts
against `cam.farClipPlane` with **no mask at all**, which is why the fallback colliders would otherwise
steal nearest-hit picks from the visual colliders whose geometry they share.

**Acceptance criteria**
- [ ] Every facility marker hovers and clicks exactly as before, with collision geometry built.
- [ ] No facility is pickable *through* another (the existing nearest-hit behaviour is unchanged).

---

## Block 6 — `VesselCollisionProbe` (Unity)

**File:** `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` (new), plus an attach in
`DemoFreePlayHost.cs` beside the existing `FlightGroundCollider` attach (`:708-711`).

**Responsibility.** Each frame, for the active vessel:

1. Read sim's sphere list (body-fixed metres).
2. Sweep each sphere from **the last pose that was clear of all obstacles** to the current pose, masked to
   the collision layer. Never start a query from inside geometry — that is the whole reason the sweep is
   anchored to the last clear pose rather than the previous frame's pose.
3. Convert hits back to body-fixed sim coordinates and report them, with the readiness flag from
   `FacilityCollisionBuilder`, to the session.
4. Update the last-clear pose only when the sweep was clear.

Use `FlightGroundCollider`'s `SimToUnity` / `UnityToSim` convention (sim Z-up ↔ Unity Y-up). Follow its
lead and keep a local copy rather than sharing one — these two components have different origins and
conflating them is a trap the existing file documents.

**Acceptance criteria**
- [ ] Sweeps are masked to the collision layer only; they never hit terrain, markers, occlusion proxies or
      the craft's own `COL*` meshes. **This is the defect Block 0 measured** — an unmasked cast from the
      vessel returns `COL3 @ 0.008 m`. Assert the mask explicitly rather than relying on the sweep origin.
- [ ] The probe does not run while `WorldScale.Factor != 1` (map view sets it to `1e-6`).
- [ ] A reported hit distance, converted to metres, matches a measured separation to within the skin width.
- [ ] With readiness false, nothing is reported.
- [ ] The vessel is never observed inside facility geometry across any approach direction or speed
      reachable in one step.

---

## Block 7 — Tune, verify, document

- Skin width, the up-normal tolerance for roof landings, and sphere count.
- Report the two coverage numbers the plan's checks 11 and 13 ask for: per-facility collider coverage
  against `17` §8.3's census, and `PartLoader`'s name-match fallback rate. Both are findings in their own
  right — a poor coverage fraction is the predicted consequence of the out-of-scope primitive decode, and a
  high fallback rate would be evidence bearing on `02` §8.7's `[P]`, which belongs back in the workshop.
- Work the in-Editor verification table in `docs/plans/042-facility-collision.md` **in full**, and report
  each row's actual result. Row 1 (stopping distance against `20` §10's published 72.6 m) is the one whose
  answer nothing in the new code computes — it is the row that catches a frame, sign or unit error, so do
  not skip or approximate it.
- Update `docs/09-simulation-core.md` with the contact model and the seam's frame contract.

---

## Implementation notes

- **`unity/sync-plugins.ps1` after Blocks 1–3**, before any Unity script references the new sim types.
  The Editor compiles against the plugin DLLs in `unity/Assets/Periapsis/Plugins/`, not against `sim/`
  source. Skipping this produces a `CS0103` with no obvious cause. This is part of *this* task's gate.
- **C# 9 in `unity/Assets/`.** Modern C# is fine in `sim/` and `data/` only.
- XML doc comments on every new public type and member, in the register the surrounding code uses:
  state the contract, and state the reasoning where a reader would otherwise reach for the wrong thing.
  `FlightGroundCollider` is the house style for this.
- The `#pragma warning disable CS8632` header that every Unity script carries.
- Do not touch `FacilityModelBuilder`'s existing colliders, the launch-pad deck path, or
  `ClampCameraDistance`.

## Review focus for whoever checks this

Per `how-to-implement-a-plan.md`: every defect that has escaped delegation in this project has been at a
seam, and each one passed its own block's tests. The question is not "is this block right?" but "do these
two blocks agree?" Specifically:

- **Frame.** Block 3 and Block 6 must agree that everything crossing the seam is body-fixed rotating
  metres, and the rotation angle must be taken at the same universal time on both sides.
- **Sign.** The contact normal points *out of the obstacle*. Check which way the sweep's reported normal
  actually points before trusting it, and check that the velocity projection subtracts rather than adds.
- **Units.** Metres on the sim side, metres in the scene. `WorldScale.Factor` is 1 in flight and in the
  hub (measured), so a `Factor` multiply or divide anywhere in the contact path is a defect, not a
  conversion — it would be a no-op today and silently wrong the moment map view sets it to `1e-6`. The
  correct handling of map view is *not running*, not scaling.
- **Layer.** Every query masked; nothing left casting unmasked. This is the whole defect Block 0 measured,
  and it will come back the moment one call site forgets.
- **Double-counting.** A vessel resting on a facility roof must not be resolved by both the facility
  contact path and the ground surface hold in the same step.
- **Provenance.** Block 1 must not have guessed at any undecoded payload. Check that nothing reads
  `MeshCollider`/`BoxCollider`/`CapsuleCollider` fields or `.mu` tags 23/26/27/28 — presence only. An
  invented collider shape is a spec violation dressed as a feature, and it will read as plausible.
