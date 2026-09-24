# 042-facility-collision.md — Vessels stop at buildings, planets and pad structures

## Goal

A craft that flies, falls or drives into a space-centre building stops at its surface instead of passing
through it. Coming in slowly, it comes to rest against the wall or on the roof and stays there; coming in
fast, it is destroyed by the same rule that already destroys a craft that hits the ground too hard. The
existing ground and launch-pad behaviour is unchanged by this — it becomes one case of a single contact
model rather than the only case there is.

---

## Problem

### Observed symptom

Vessels pass straight through every facility at the space centre — the assembly building, the pad
structures, the runway edges, the towers. Nothing stops them and nothing is reported. Ground contact works
(a craft lands on terrain and on the pad deck), so the failure is specific to *facility* geometry.

### Root cause

The handoff brief that prompted this plan identified the shape of the problem correctly but named the
wrong mechanism, and the correction matters because it forecloses a whole family of would-be fixes.

**There is no `Rigidbody` anywhere in this project.** Not on the vessel, not kinematic, not anywhere —
`grep -rn Rigidbody unity/Assets/Periapsis` returns only three matches, all of them prose in XML doc
comments (`FlightGroundCollider.cs:16,39`, `FacilityModelBuilder.cs:106`). The brief's diagnosis
("kinematic-vs-static generates no contacts") reaches the right conclusion for a reason that is weaker
than the truth. The actual situation is:

- The vessel's Unity presence is a **display transform only**. `PartVesselRenderer` positions a vessel
  root each frame from `sim/` state (`PartVesselRenderer.cs:1429` sets its scale, the position comes from
  the session's captured frame). Nothing about the vessel participates in Unity physics at all — it is
  drawn where sim says it is, full stop.
- Facility geometry *does* carry colliders: `FacilityModelBuilder.cs:105-117` attaches one static,
  non-convex `MeshCollider` per visual mesh leaf. Those colliders exist, and they are load-bearing — but
  for **pointer picking**, not physics (`InteractiveMarker.cs:24-31, 498`: one `Physics.RaycastAll` per
  frame, shared across markers, mapped back by `GetComponentInParent`).

So the two halves have never been connected. Unity has geometry and no moving body; sim has a moving body
and no geometry. No configuration of colliders, layers or rigidbody flags would have produced a contact
event, because no Unity-side object ever moves through that geometry in the first place. Contact has to be
*asked for*, by a query, and then acted on by sim.

### Why casting has been "hard to get working at all" — measured, 2026-09-22

**This section previously advanced a scale hypothesis at some length. It was measured and it is wrong.
The refutation is recorded here rather than deleted, because the reasoning that produced it is a trap
worth marking.**

The retracted claim: that `SpaceCenterController.LateUpdate` refits `_siteRoot` to `WorldScale.Factor`
each frame, that `Factor` is `CloseUpFactor.Compute`'s log-lerp between `1/6000` and `1`, that it
therefore only reaches 1 within 20 m of camera orbit, and that facility colliders are consequently
sub-unit and inside PhysX's unreliable range during flight.

Measured in the live editor, craft paused on the runway, camera ≈100 m out:

```
WorldScale.Factor   = 1.000000
KSC_Site lossyScale = (1.0, 1.0, 1.0)
```

`SolarSystemCamera.cs:220-238` sets `WorldScale.Factor = 1f` in hub mode **and** in flight. Only the
M-key map view drops it to `MapDisplayFactor` (`1e-6`), and the editor pins it to 1 as well.
`CloseUpFactor` still exists and still computes that log-lerp, but **it no longer drives
`WorldScale.Factor`** — its surviving role is orbit framing distances (`SolarSystemCamera.cs:873`).

Where the error came from is worth recording, because it was not purely careless: `19` §4 read
*"close-up modes pin `WorldScale.Factor` to the `CloseUpFactor` ceiling (1)"*, which implies the value
is that log-lerp's output and therefore below 1 whenever the camera is beyond 20 m. Reading
`CloseUpFactor.Compute` appeared to corroborate a contracts document rather than contradict it, so the
call site was never checked. **`19` §4 has been corrected in place** with the measurement and a note on
why the old wording misleads. The lesson generalises: a contracts doc and a type that *looks* like its
implementation can agree with each other and both be stale — the call site is the oracle.

**The real cause, measured: every collider in the scene is on layer 0, and a cast from the vessel hits
the vessel.**

```
A) Physics.Raycast from vessel centre toward the VAB : COL3 @ 0.008 m
B) RaycastAll, same ray, 3 hits total:
        0.008 m  COL3                         (the craft's own hull)
       77.609 m  End09_lights                 (runway)
     1157.776 m  model_vab_exterior_main_v30  (the VAB)
```

`Vessel_0` carries five `MeshCollider`s of its own — `COL3` ×2, `collider_base`,
`collider_base.collider`, `node_collider` — built by `PartLoader`'s `COL*` name routing (`:388`). The
`039d` ground patch is present too (289 × 300 × 80 m). All 210 colliders in the scene — craft,
facilities and ground patch alike — are on **layer 0**, and nothing masks them. So an unmasked cast from
the vessel returns an 8 mm hit on the craft's own hull, every time, and never reaches the building.

That is a complete explanation of "works on approach, silent once penetrating" and of "hard to get
working at all", and it is **none of the four hypotheses** — not the originating brief's three, not the
scale one above.

Two further measurements, both contradicting assumptions carried in the brief:

- Casting is otherwise **healthy and metre-accurate**. The VAB's exterior mesh is hit at 1157.776 m; a
  `SphereCast` of radius 3 m returns 74.328 m against a ray's 77.609 m, exactly the 3 m lead a sphere of
  that radius should give.
- `Physics.OverlapSphere` **does** return non-convex `MeshCollider`s — 8 of them around the craft. The
  brief's claim that overlap queries do not support non-convex meshes is wrong as stated; it is
  `Collider.ClosestPoint` and `Physics.ComputePenetration` that fail on non-convex geometry.
- `Physics.queriesHitBackfaces` is `False`, as the brief predicted — and irrelevant, because the ray
  never left the craft.

### The collision geometry already exists, is documented, and is being discarded

The original authors collision geometry for every part and every building, the specs record it, and this
codebase throws it away on **both** sides.

**Craft parts — `.mu` chunk tags (`02` §5, §8.7, §8.8).** Collider chunks are a confirmed part of the
format's vocabulary, present in every format version (`02` §6's table), and the spec's own oracle table
counts **1,704 collider objects** across the corpus (`02` §10 item 2).

| Tag | Size | State in `data/` today |
|---|---|---|
| 25 | computed | **Decoded** — wrapper + embedded mesh (`02` §8.7, 1,006 occurrences, 1,005 parse completely). `MuMeshExtractor.cs:296` reads it into the *same* `allMeshes`/`objectMeshes` lists as a tag-7 render mesh. `MeshData` has no flag to tell them apart. |
| 23 | 40 | **Skipped by size** (`MuMeshExtractor.cs:262`, `MuReader.cs:315`). `uint32`, six floats, `0xFFFFFFFF`, float — the six floats read as size and centre; on a unit cube exactly `(1,1,1)` and `(0,0,0)` (`02` §8.7). |
| 26 | 21 | **Skipped by size.** Byte then four floats. |
| 27, 28 | 29 | **Skipped by size.** Byte then six values. |

`PartLoader.cs:388` therefore routes colliders by **name** — `COL*` or `*collider*`. That heuristic
exists because the format's own signal was read at extraction and discarded. Confirmed in the live
scene: the craft's five colliders are named `COL3`, `collider_base`, `collider_base.collider`,
`node_collider` — a name match, not a format read. (`collider_base` and `collider_base.collider` carry
identical bounds, which looks like a double-add worth checking during implementation.)

**KSC buildings — measured both sides, 2026-09-22.** The scene builds each facility at its **highest**
tier, not tier 1. Node counts identify the source prefab uniquely (`assetprobe facilitytally` against
`sharedassets9.assets`, versus a live scene census):

| Facility | Built prefab | Authored MC / BC / CC | Authored total | Colliders in scene |
|---|---|---|---|---|
| VehicleAssemblyBuilding | `VABLevel4` (113 nodes) | 6 / 47 / 15 | **68** | 19 |
| ResearchAndDevelopment | `RnDLevel4` (113) | 29 / 22 / 6 | **57** | 38 |
| LaunchPad | `LaunchPadLevel4` (149) | 12 / 44 / 26 | **82** | 17 |
| SpaceplaneHangar | `SPHLevel3` (80) | 8 / 32 / 16 | **56** | 8 |
| TrackingStation | `TrackingStationLevel3` (45) | 23 / 0 / 0 | **23** | 23 |
| Administration | `AdminLevel3` (36) | 15 / 1 / 0 | **16** | 21 |
| Runway | `RunwayLevel3` (74) | 11 / 1 / 0 | **12** | 20 |
| AstronautComplex | `ACLevel3` (11) | 2 / 0 / 0 | **2** | 2 |
| MissionControl | `MCLevel3` (10) | 2 / 0 / 0 | **2** | 2 |
| Crawlerway | `CrawlerwayLevel*` (2) | 1 / 0 / 0 | **1** | 1 |
| **Total** | | **109 / 147 / 63** | **319** | **171** |

Three things follow, and the third overturns an earlier draft of this plan.

1. **The scene's colliders have no relationship to the authored ones.** `cols == MeshFilters ==
   MeshRenderers` for every single facility, and `MeshFilter`-without-`MeshRenderer` count is **0** —
   one non-convex collider per visual mesh, exactly what `FacilityModelBuilder.cs:105-117` does.
   Against the authored counts that is 9.5× *over* on the VAB and 3× *under* on the launch pad. It is
   not an approximation of the authored collision; it is unrelated to it.

2. **The authored geometry's placement survives; only its mesh is gone.** 56 nodes under `KSC_Site` carry
   collision names and exist as empty transforms with no mesh, no renderer and no collider:
   `collider_support_1/2/3` (×12 each), `LadderCollider` (×7), `runway_collider`, `collider_box_2/3`,
   `collider_roost`, and six `model_*_ground_collider_v4N` nodes — the `*_collider_v4N` convention
   `17` §8.3 names. `FacilityModelExtractor`'s exclusion path emits the node's transform and an empty
   mesh list, so the hierarchy keeps the *where* and drops the *what*.

3. **Two thirds of the authored collision on the built tiers is primitive, not mesh.** 147 `BoxCollider` +
   63 `CapsuleCollider` against 109 `MeshCollider` — **210 of 319, 66%**. An earlier draft of this plan
   assumed tier 1 and concluded the primitive decode was a minor gap worth deferring. At the tiers
   actually built it is the *majority* of the collision geometry, and it is worst precisely on the
   buildings a player collides with most: the VAB is 6/68 mesh-based (9%), the launch pad 12/82 (15%),
   the hangar 8/56 (14%). See `## Solution` Decision 1 for what this forces.

> Denominator note: `facilitytally` matched 30 scene roots on `/Level[0-9]$/` and reports 422 `MeshCollider`
> / 173 `BoxCollider` / 69 `CapsuleCollider` across them, against `17` §8.3's 425 / 173 / 73 over 33 tier
> prefabs. Three prefabs fall outside that regex; the per-facility rows above are unaffected, since each
> was matched individually by exact node count.

### Why this matters

The space centre is currently scenery. Everything built in `036`–`038` — real facility meshes, real
materials, real interiors — is geometry the player flies through. Landing back at the pad, taxiing a plane
off the runway, clipping the assembly building on a bad ascent: all of it reads as a bug, and it is the
most visible unfinished thing in the flight scene.

---

## Solution

### The shape: Unity detects, sim decides

Split detection from response, along the same seam `039d` already established and which this plan
finally puts to use:

- **Unity performs geometric queries.** It is the only side that has triangle geometry in a spatial index.
- **`sim/` decides what a contact does to vessel state.** Position, velocity, landed/crashed latches —
  none of that moves out of sim, and no `UnityEngine` type enters it (ADR-002).
- **No new interface is needed.** `unity/` already calls into sim (`DemoFreePlayHost` → `Session`), so the
  seam is a new public method on the session that Unity calls with a plain sim-typed contact record. This
  is exactly the arrangement `FlightGroundCollider.TryGetContact` was written for — that method has sat
  unconsumed since `039d` (nothing in the repo calls it; wheel contact went analytic instead). This plan
  builds the same pattern and *does* wire it up.

`sim/` already contains the precedent for the response half: `VesselActivationRanges.ResolveSphereCollision`
(`sim/Physics/VesselActivationRanges.cs:41`) separates two overlapping bounding spheres and bounces the
closing speed, with restitution 0.15, used for vessel-vs-vessel while unpacked
(`DemoFreePlaySession.cs:3450`). Facility contact is the same operation against an infinite-mass partner.

### Decision 1 — geometry source: authored mesh colliders where readable, visual meshes where not

The measurement above forces a choice this plan cannot dodge. Three options, and none is clean:

| Option | Coverage of authored collision | Problem |
|---|---|---|
| (a) Authored `MeshCollider`s only | 109 of 319 (34%); VAB **9%**, pad 15%, hangar 14% | *Worse than today* on the biggest buildings. Correct shapes, most of the building missing. |
| (b) Visual meshes, as today | Geometrically complete, but unrelated to authored collision | Collides against decorative shells and occlusion proxies; 9.5× over on the VAB. |
| (c) Decode the primitives first | 100% | Blocks this plan on a workshop specification milestone. |

**Chosen: (a) where an authored `MeshCollider` is present, (b) as the fallback on any node whose authored
collider is a primitive we cannot yet read.** Every node therefore gets *some* collision, the shape is
right wherever the data lets it be, and no node silently loses collision because its authored collider
was a box. (c) remains the upgrade path and it is a genuine one: when the primitives are decoded, the
fallback retires node by node without touching the query or response layers.

What is in scope, and how deep the authored channel is reachable:

| Source | Reachable today? | This plan |
|---|---|---|
| Part tag-25 embedded meshes | **Yes** — decoded, already in `ObjectNode.Meshes`, merely indistinguishable from render meshes | **In scope.** Provenance flag on `MeshData`; `PartLoader` consumes it instead of matching names. |
| Facility collider-only nodes | **Yes** — dropped by `FacilityModelExtractor`'s `hasMeshRenderer` filter, but the mesh is reachable through the ordinary `MeshFilter` path, and `20` specifies the `Mesh` layout at zero anomalies across 2,156 of 2,156 objects | **In scope.** Emit them flagged as collision. Measured: 56 such nodes survive as empty transforms today. |
| Facility `MeshCollider` **presence** | **Yes** — the component class ID is visible on the `GameObject`; this is how the table above was counted | **In scope, with a stated assumption.** Use the sibling `MeshFilter`'s mesh. Assumes `MeshCollider.m_Mesh` equals `MeshFilter.m_Mesh` — Unity's usual convention, **not verified**. Mark `[P]` at the call site. |
| `MeshCollider.m_Mesh` (classId 64 payload) | **No** — `14` §7.19 decodes `Renderer`/`MeshRenderer`; no collider class is decoded | Out of scope; would retire the `[P]` above. |
| `BoxCollider` / `CapsuleCollider` (65 / 136) | **No** | Out of scope. **210 of 319 authored colliders**, hence the fallback. |
| Part tags 23 / 26 / 27 / 28 | **No** — skipped by size; `02` §8.8 gives sizes, semantics `[P]`/`[H]` | Out of scope. |

**Why the "No" rows stay out of scope, and it is not effort.** Decoding an undecoded payload is
*specification* work, belonging in the workshop's `format-docs/` under `04-specification-standard.md`'s
bar: the whole corpus, zero unknown constructs, a confidence label, a falsification test actually run.
This plan's bar is a working, tested feature. `CLAUDE.md` is explicit that the two must not be conflated,
and a guess made here would go unchallenged because nothing in a flight scene falsifies it. Those decodes
are listed in `## Future Enhancements` with the oracles they would use.

### Decision 2 — one layer and a mask, not a parallel collider tree

**An earlier draft of this plan called for a duplicate, true-scale, invisible collider hierarchy. That is
withdrawn.** Its primary justification was the scale hypothesis, which measured false, and its remaining
justification — query isolation — is achieved far more cheaply now that the real cause is known.

What the measurement showed is that the problem is *which colliders answer a cast*, not *what scale they
are at*. `WorldScale.Factor` is 1 in flight and in the hub, so `_siteRoot`'s children are already at true
metre scale; a duplicate tree would buy nothing but a second cook of every mesh.

So: **assign the facility collision colliders their own named layer, and mask every query.**

- The probe casts against that layer only. It cannot hit the craft's own hull, the `039d` ground patch,
  interactive markers or occlusion proxies — the failure measured above becomes impossible rather than
  avoided.
- `InteractiveMarker`'s shared pointer `RaycastAll` (`:498`) must exclude the same layer, or the collision
  colliders steal nearest-hit picks from the visual ones beside them. **Required, not optional.**
- One named layer in `TagManager.asset`. Slots 3 and 6–29 are free (30 = `Navball`, 31 = `PartPreview`).
- Look it up by name, as `Navball.cs:1034` already does.

One consequence worth stating: because option (b)'s fallback reuses the *existing* visual-mesh colliders,
those objects would need to be on the collision layer while also remaining pickable. Resolve it by giving
the fallback its own collider component on a dedicated child rather than re-layering the visual node —
cheap, and it keeps picking and collision independently maskable.

**Still true, and now the sole remaining scale caveat:** map view sets `Factor` to `1e-6`. Collision is
meaningless there and the probe should simply not run when `Factor != 1`.

### Decision 3 — the vessel's sweep volumes come from its own authored colliders

A single bounding sphere around the centre of mass is what `VesselActivationRanges.CollisionRadius` already
computes, and it is wrong for this job: for a 30 m rocket it stops the craft 15 m short of a wall, and for
an aeroplane it is worse. A single ray from the CoM is wrong the other way — it lets a tank clip a tower
the ray missed.

So: **sim hands Unity a small list of spheres in vessel-body metres** (centre + radius each), and Unity
sweeps them. This keeps the vessel's shape abstraction in sim — where the craft is defined — and keeps the
seam narrow: one array of (centre, radius), no geometry and no engine types crossing it.

PhysX can sweep only convex shapes, so the sweep volume is a sphere regardless. What Decision 1 changes is
**what the spheres are fitted to**. In precedence order:

1. **The part's own tag-25 collision meshes**, once flagged at extraction — bounds per collision mesh,
   which is the authored answer to "what shape is this part, for contact".
2. **The part's visual bounds**, when it has no tag-25 mesh.
3. **One sphere of `VesselActivationRanges.CollisionRadius`**, when there is no usable part data at all.

One code path with a precedence chain, not three paths. The chain's level is worth reporting in the debug
overlay — a craft silently sitting at level 3 is a craft whose collision is a bounding sphere, and that
should be visible rather than inferred from odd behaviour.

Note what is *not* claimed: a sphere fitted to a collision mesh's bounds is still a sphere. Tighter volumes
(capsules along a part's axis, several spheres per part) are a refinement the seam already accommodates,
because the seam is a list — adding entries needs no contract change. The authored primitives that would
make this exact (`02` tags 23/26/27/28, a box/sphere/capsule each) are the out-of-scope decode in
Decision 1.

### Decision 4 — sweep from the last known good pose, never probe from inside

Every frame the detector sweeps each sphere from **the pose at the end of the last frame that was clear of
all obstacles** to the pose sim has just produced. A hit means the vessel would have entered geometry
during this step.

This is the classic character-controller sweep, and it is chosen specifically because:

- It never starts a query inside a collider, so the brief's hypothesis 1 (`queriesHitBackfaces` defaults
  false) cannot bite.
- It catches tunnelling within one step, which a position-only overlap test does not.
- It does not need penetration depth, so it does not depend on `Collider.ClosestPoint` or
  `ComputePenetration`, which the brief correctly notes do not support non-convex `MeshCollider`s.

The invariant it maintains is the useful one: **the vessel never gets inside the geometry**, so there is
never a penetration to recover from.

### Decision 5 — readiness is a reported fact, not an assumption

`036d` builds the site progressively across frames under a millisecond budget (the brief's hypothesis 2).
The collision tree is built on the same kind of schedule and exposes whether it is complete. "No hit" and
"not built yet" are different answers and the response layer must be able to tell them apart — otherwise a
craft flies through a half-built site and is then found *inside* a building the moment the last piece
cooks, which is exactly the state Decision 4's invariant exists to prevent. While the tree is incomplete
for the region the vessel occupies, the session is told so and takes no contact action.

### Decision 6 — response reuses the existing landed/crashed rule

In `sim/`, a contact resolves as:

- **Positional correction** — move the vessel out along the contact normal by the overlap the sweep
  reports, so the sphere rests tangent to the surface.
- **Velocity projection** — remove the into-surface component when the craft is closing (`v · n < 0`);
  leave the tangential component, so a craft slides along a wall rather than sticking to it. Restitution
  matches `VesselActivationRanges.Restitution` (0.15) so a light touch does not look like billiards,
  consistent with docking.
- **Crash or rest, by the rule that already exists.** Closing speed along the normal above
  `LandSpeedThresholdMetresPerSecond` sets `IsCrashed`; below it, with a normal close to local up, is a
  touchdown — `IsLanded` and hold. This is deliberately the *same* threshold `ApplySurfaceHold` applies at
  the ground, because a player who has learned how hard they may land should not have to learn a second
  number for roofs.

### Decision 7 — the frame that crosses the seam is body-fixed

Buildings are fixed to the rotating body. Body-fixed (rotating) sim coordinates are the only frame in which
an obstacle is stationary, and it is the frame `FlightGroundCollider.TryGetContact` already uses for exactly
this reason. Contact points, normals and sphere centres all cross the seam body-fixed, in metres.
`PhysicsState` keeps position and velocity in *inertial* axes, so the conversion through
`BodyFixedFrame.FromInertial` / `ToInertial` at the session boundary is the highest-risk line in this plan.

### What is deliberately not done

- **Unity is not given authority over vessel motion.** Adding a dynamic `Rigidbody` and letting PhysX
  integrate the craft would "work" and would invert ADR-002's dependency direction at the most important
  point in the codebase. Not a candidate.
- **Collision detection is not moved into `sim/`.** It would mean building a spatial index and a narrow
  phase to replace PhysX. `20` §10 (per-mesh `m_LocalAABB`, reproduced bit-exactly) and `17` §5 (placement)
  mean the geometry is available in principle, and `SurfaceQuery` is precedent for sim-side contact — but
  that is a large project to replace something already present and working. Recorded as considered and
  declined, not as impossible.
- **Vessel-vs-vessel** is unchanged; `ResolveUnpackedCollisions` keeps its bounding spheres.
- **Facility destruction** is out of scope. A craft that crashes into a building destroys the craft, not the
  building.
- **`ClampCameraDistance`** (`SpaceCenterController.cs:923`, still a passthrough with a TODO) stays out of
  scope. It is camera-only presentation and has no bearing on vessel state.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Model/ModelExtract.cs` | Modify | Add a collision/render provenance flag to `MeshData` — the format already distinguishes them (tag 25 vs tag 7) and the distinction is currently dropped. |
| `data/Model/MuMeshExtractor.cs` | Modify | Set that flag at `:296` (tag 25) and at the tag-7 branch. Byte consumption is unchanged; this records what was already read. |
| `data/Scene/FacilityModelExtractor.cs` | Modify | Stop discarding collider-only nodes at `:322-345`; emit them flagged as collision. Record `MeshCollider` component presence per node so the builder can attach colliders only where the original did. |
| `unity/Assets/Periapsis/Scripts/PartLoader.cs` | Modify | Route colliders by the new flag instead of matching `COL`/`collider` in the node name (`:388`). Keep the name match as a logged fallback for one milestone, and report how often it fires — that number says whether `02` §8.7's `[P]` holds in practice. |
| `sim/Physics/ObstacleContact.cs` | New | The contact record and the pure response maths — separation, velocity projection, crash/rest classification. Unity-free, unit-testable. Not folded into `VesselActivationRanges` (that type is about activation ranges and vessel-vs-vessel) but modelled on `ResolveSphereCollision`. |
| `sim/Physics/VesselCollisionShape.cs` | New | Derives the vessel's sphere list via Decision 3's precedence chain: authored collision-mesh bounds, then visual bounds, then a single `VesselActivationRanges.CollisionRadius` sphere. Reports which level it used. |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | The public seam: expose the current sphere list in body-fixed metres; accept reported contacts and apply them within the step, after the surface hold, before the commit. Also the readiness flag's consumer. |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityCollisionBuilder.cs` | New | Assigns collision geometry to the named layer: the authored collision mesh where Block 1 flags one, a fallback collider on a dedicated child where the authored collider is an unreadable primitive. Reports readiness and per-facility coverage against the authored census. Not a duplicate hierarchy — see Decision 2. |
| `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` | New | Per-frame sweep of sim's sphere list against the collision layer; converts hits to body-fixed sim coordinates; hands them to the session. Keeps the last-clear pose. |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` | Modify | Drive `FacilityCollisionBuilder` as structures complete; tear down in `DestroySite`. |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/InteractiveMarker.cs` | Modify | Mask the shared pointer `RaycastAll` off the collision layer. **Required** — without it the fallback colliders steal nearest-hit picks. |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Attach `VesselCollisionProbe` alongside the existing `FlightGroundCollider` attach (`:708-711`). |
| `unity/ProjectSettings/TagManager.asset` | Modify | One named layer for facility collision. Measured free: slots 3 and 6–29 (30 = `Navball`, 31 = `PartPreview`). |
| `tests/Periapsis.Sim.Tests/ObstacleContactTests.cs` | New | Response maths, Unity-free. |
| `tests/Periapsis.Sim.Tests/VesselCollisionShapeTests.cs` | New | Sphere-list derivation, including the precedence chain and the degenerate fallback. |
| `tests/Periapsis.Data.Tests/` | New/Modify | Collision-vs-render provenance survives extraction on real corpus files, for both `.mu` parts and facility scene nodes. |
| `docs/09-simulation-core.md` | Modify | Record the contact model and the seam contract. |

---

## Implementation Order

0. ~~**Diagnostic.**~~ **Done, 2026-09-22 — see `## Problem`.** The scale premise measured false
   (`Factor == 1` in flight); the real cause is unmasked casts hitting the craft's own hull at 0.008 m,
   with all 210 scene colliders on layer 0. `queriesHitBackfaces` is `False` and irrelevant. The
   authored-vs-scene collider census was taken at the same time and is in `## Problem`. Decision 2 was
   rewritten as a result.

1. **`data/` provenance flag, both formats.** Flag tag-25 vs tag-7 meshes in `.mu` extraction; stop
   dropping facility collider-only nodes and record `MeshCollider` presence per node. Byte consumption must
   not change — this records a distinction that is already read and then discarded, so every existing
   extraction test stays green untouched. Switch `PartLoader` to the flag, keeping the name match as a
   logged fallback, and **report how often the fallback fires**: that number is the practical test of
   `02` §8.7's `[P]` reading of tag 25 as collision geometry, and it is worth knowing whichever way it
   comes out.

2. **`sim/` response maths and shape derivation**, with tests, before any Unity work. These are pure and
   independently verifiable; get them right in isolation.

3. **The session seam.** Expose the sphere list; accept contacts; apply them in the right place in the
   step. Prove the ordering against `ApplySurfaceHold` with a headless test (`tools/Headless`) — a lateral
   push must survive the next frame's radial pin.

4. **`FacilityCollisionBuilder`.** Put collision geometry on the named layer — authored mesh where Block 1
   flags one, fallback child collider where the authored collider is an unreadable primitive. Emit the
   per-facility coverage fraction against the authored census here, not later.

5. **Mask `InteractiveMarker`.** Do this in the same step as 4, not after — the hub is unusable in between
   and a "markers stopped working" report would otherwise land on someone with no reason to connect it.

6. **`VesselCollisionProbe`.** Sweep, convert frames, report. This is the step where the frame conversion
   defect will happen if it is going to.

7. **Tune and verify in-Editor.** Contact offsets, skin width, the up-normal threshold for roof landings.

---

## Verification

### In-Editor checks — the only ones that find the defects this project actually gets

Per `how-to-implement-a-plan.md`: every Unity-side defect in this project has been found by a human looking
at the screen. At least one check must have an answer known independently of the code under test.

| # | Check | Expected | Why it is independent |
|---|---|---|---|
| 1 | **The distance check.** Fly the craft horizontally into the tier-1 assembly building at walking pace, along a cardinal direction, and read off the stopping distance from the building's placement origin. | Stops at ≈ 36.3 m (half of `20` §10's **72.6 m** x-extent) plus the vessel sphere radius, ± a skin width. | 72.6 × 70.4 × 57.7 m comes from `20` §10's `m_LocalAABB`, reproduced bit-exactly from the shipped bytes. **Nothing in the new code computes it.** A frame, sign or unit error will not land on this number. |
| 2 | Approach the same wall from each of the four sides and from above. | Stops at the wall each time; no side passes through. | A sign error is typically one-sided; a frame error is uniform. |
| 3 | Descend slowly onto a flat facility roof. | Lands; `IsLanded` true; stays put across frames; does not sink, drift or oscillate. | |
| 4 | Descend onto the same roof fast. | `IsCrashed`, at the same speed threshold that already crashes a craft on dirt. | |
| 5 | Slide along a wall under thrust. | Slides; does not stick, and does not accelerate along the wall. | An energy-adding projection error shows here immediately. |
| 6 | Enter the hub and click every facility marker. | Hover and click unchanged from today. | Catches the `InteractiveMarker` masking regression. Measured baseline: 171 pickable visual colliders under `KSC_Site`, all currently layer 0. |
| 7 | Enter the site and fly at a building **during** the progressive build. | Never ends up inside a building once the build completes. | Catches the readiness defect. |
| 8 | Zoom from 5 m out to map view (M) while resting against a wall, then back. | No movement, no jitter, no release. The probe must stop running while `Factor != 1` and resume cleanly. | Map view is the one remaining place `Factor` is not 1 (`1e-6`); this is the only surviving scale case. |
| 9 | Drive a rover into a building. | Stops; wheel behaviour otherwise unchanged. | Catches interference with `ApplyWheelDriving`. |
| 10 | Launch from the pad, ordinary ascent. | Exactly the behaviour of today — pad deck hold, lift-off, nothing new triggering. | The pad deck path (`_standingOnPadDeck`, `TryContactRadius`) is untouched by this plan and must stay that way. |
| 11 | **Coverage census.** For every built facility, log authored-mesh colliders built vs fallback colliders used, against the authored census now measured in `## Problem`. | The authored-mesh share should reproduce the measured table: VAB 6/68, R&D 29/57, pad 12/82, hangar 8/56, tracking station 23/23. Fallbacks make up the rest. | The authored counts come from `assetprobe facilitytally` over the shipped bytes. **Nothing in the new code computes them.** A builder that attaches colliders by the wrong rule will not reproduce this distribution. |
| 12 | Fly at the VAB (9% authored-mesh, so mostly fallback geometry) and at the tracking station (100% authored mesh). | Both stop the craft. The tracking station's contact should sit on authored hulls; the VAB's on fallback visual meshes. | Exercises both branches of Decision 1's hybrid. If only one works, the fallback wiring or the authored wiring is broken, and the pair says which. |
| 13 | Part collider provenance: log the `COL`/`collider` name-match fallback rate across the stock part catalogue. | A number, reported. | If it fires rarely, `02` §8.7's `[P]` holds in practice. If it fires often, the tag-25 reading is weaker than the spec suggests, and that belongs back in the workshop as a finding. |

### Unit tests (`sim/` and `data/`, no Unity)

- Separating contact (`v · n ≥ 0`) is a no-op on both position and velocity.
- Closing contact removes exactly the normal component and preserves the tangential one.
- Kinetic energy after resolution never exceeds energy before, for any input. Assert the inequality
  directly — not a recomputation of the same expression.
- Crash threshold: a closing speed one unit either side of `LandSpeedThresholdMetresPerSecond` classifies
  differently, and the test references that *symbol*, not a literal.
- Sphere-list derivation covers the craft: every part's position ± its extent lies within the union of the
  spheres. Assert against part data, not against the deriving function's own arithmetic.
- Degenerate craft (no parts, no extents) yields exactly one sphere of `CollisionRadius`.
- Provenance survives extraction: a `.mu` part with known collision meshes reports them as collision, and
  its render meshes as render, on real corpus files.
- Byte consumption over the `.mu` corpus is unchanged by the flag — the existing extraction tests pass with
  no edits.

### Regression

- `dotnet test` green across `tests/Periapsis.Sim.Tests` and `tests/Periapsis.Data.Tests`.
- Existing headless flight scenarios unchanged.
- `unity/sync-plugins.ps1` run after the `sim/` and `data/` changes, before the work is called done.

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| **The frame conversion at the seam.** Body-fixed vs inertial, with a rotating body between them. This is where `024`/`025` lost time. | **High** | Verification check 1 gives a number that is wrong under any frame error. The probe and the session must be reviewed side by side for agreement on frame, units and origin — not each on its own. |
| ~~The scale diagnosis turns out to be wrong.~~ | — | **Resolved: it was wrong.** Measured `Factor == 1` in flight; Decision 2 rewritten from a parallel tree to a layer and a mask. Retained as a row so the change is legible rather than silent. |
| **Primitive colliders are not decoded — 210 of 319 authored colliders (66%) on the built tiers.** Worst where it matters most: VAB 6/68 authored-mesh, pad 12/82, hangar 8/56. | **High** | Decision 1's hybrid: those nodes fall back to their visual mesh, so nothing loses collision — but the *shape* is the decorative shell, not the authored hull. This is the plan's largest known compromise and it is the reason Future Enhancement §1 is worth doing soon. Do **not** substitute an invented box: a collider that is not in the data is exactly the guess the spec process exists to prevent. |
| The assumption that a facility `MeshCollider`'s `m_Mesh` equals its sibling `MeshFilter`'s. | Medium | Unity's usual convention, unverified here. Marked `[P]` at the call site. Falsifiable cheaply once classId 64 is decoded; until then a wrong case shows up as a collider whose shape does not match its building, which check 1's distance measurement would catch for the facilities it covers. |
| `02` §8.7's tag-25-is-collision reading is `[P]`, not `[C]`, and the plan leans on it. | Medium | Check 13 measures the fallback rate, which is the practical falsification. If the reading is wrong, the symptom is parts with absent or wrong-shaped collision, not a crash — and the name heuristic is still there as a fallback for one milestone. |
| Changing `PartLoader`'s collider routing regresses part loading, which many plans depend on. | Medium | The name match stays as a logged fallback for one milestone rather than being deleted, so a miss degrades to today's behaviour instead of to no collider. |
| Cook cost of fallback colliders stalls the progressive build. | Low–Medium | Much smaller than the withdrawn parallel tree: the visual colliders already exist and are already cooked (171 measured), so the fallback reuses them rather than cooking more. Measure frame time on hub → flight regardless. |
| `InteractiveMarker` regression — hub picking silently degrades. | Medium | Masking is a required step in the same block as the tree; check 6 covers it. |
| Response fights `ApplySurfaceHold`'s radial pin, producing jitter or a craft that creeps. | Medium | Ordering is fixed and tested headlessly (step 3). `PinToRadius` preserves direction and sets magnitude, so a lateral correction survives — verify rather than assume. |
| Self-hits reappear because something new lands on layer 0. | Medium | The probe masks to one layer, so a new collider is excluded by default rather than included. The failure mode is a *missed* contact, not a phantom one — and check 1's distance number catches it. |
| Sphere approximation is coarse: a craft stops a little short of thin geometry, or clips a ladder. | Low | Accepted. The seam is a list, so refinement needs no contract change. |
| Very fast contact within one step at high time warp. | Low | Warp is unavailable at low altitude on rails; the sweep covers one step's travel, which is the same guarantee the ground path gives. Record the limit rather than engineer around it. |
| Layer index choice collides with a future package's expectations. | Low | Name it; look it up by name (`LayerMask.NameToLayer`), as `Navball.cs:1034` already does. |

---

## Future Enhancements

The first two are **workshop specification milestones**, not implementation tasks — they belong in
`format-docs/`, under `04-specification-standard.md`'s acceptance bar, and each has a real corpus and a
real oracle. They are listed here because this plan measures the gap they close, not because this plan
should do them.

1. **Decode the facility collider components — `MeshCollider` (64), `BoxCollider` (65),
   `CapsuleCollider` (136). This is now the highest-value follow-up, not a nice-to-have**: it is 66% of
   the authored collision on the tiers the game actually builds, and it retires Decision 1's whole
   fallback branch. 425 + 173 + 73 instances across the 33 tier prefabs (`17` §8.3, `[C]` counts);
   109 / 147 / 63 on the ten built prefabs specifically (measured, `## Problem`). `14` §7.19 decoded `Renderer`/`MeshRenderer` to `[C]` by exact byte consumption against 3,806
   renderers; the same method applies, and these classes are far smaller. Oracles available: every
   `MeshCollider.m_Mesh` must resolve to a real `Mesh` (the `20` §9 corpus of 2,156 of 2,156 is the target
   set), and a `BoxCollider`'s size and centre must land inside its node's own `m_LocalAABB`, which `20`
   §10 reproduces bit-exactly. That second one is a genuine falsification test rather than a plausibility
   check. What it buys here: the 246 primitive colliders this plan cannot build, and an end to the `[P]`
   assumption that a mesh collider shares its sibling filter's mesh.

2. **Decode the `.mu` primitive collider chunks — tags 23, 26, 27, 28.** Sizes are `[C]` (`02` §8.8: 40,
   21, 29, 29 bytes) and partial field readings exist (`02` §8.7: a `uint32` then size and centre triples,
   exactly `(1,1,1)` and `(0,0,0)` on a unit cube). 1,704 collider objects corpus-wide (`02` §10 item 2)
   is a large sample, and the natural oracle is the same one `02` used throughout: a decoded box, sphere
   or capsule must contain the part's own render geometry, across the whole catalogue, with the
   denominator reported. What it buys here: Decision 3's sphere list becomes the authored box/sphere/capsule
   set, which is both tighter and directly sweepable by PhysX — a strictly better vessel shape, with
   provenance, for free.

3. ~~**Generalise the launch-pad deck.**~~ **Required, not optional — see `042b`. Correction, 2026-09-24.**
   This item read: *"`TryContactRadius`'s footprint test and `_standingOnPadDeck` latch are a hand-built
   special case of 'the vessel is resting on a facility surface'. Once roof landings work, the pad becomes
   one instance of that and the special case can retire. Not in this plan: it is the one path that
   currently works, and `027`/`011` behaviour is worth more than the tidiness."*

   **The judgement was wrong in one word: "tidiness".** It is not tidying, it is the mechanism roof
   landing needs. Without it `ApplySurfaceHold` pins a roof-landed craft to the *terrain* radius and
   teleports it to the base of the building, because `TryContactRadius` knows about exactly one raised
   surface — the pad. The implementation then guarded facility contact behind `IsLanded` to stop the
   fight, which disabled rover collision entirely. Two shipped defects, one deferred generalisation.

   What the item got right, and `042b` preserves: the pad is the one path that reliably works, and its
   behaviour is worth more than the refactor. `042b` Block 1 is therefore explicitly behaviour-preserving,
   gated on the pad's contact radius coming out bit-identical.

   The lesson worth carrying: **"the special case can retire" and "the special case is the only
   implementation of a rule we now need generally" are the same sentence read two ways**, and only the
   second one tells you it is a dependency.

4. **`ClampCameraDistance`.** With a collision layer in place, the standing TODO at
   `SpaceCenterController.cs:923` is a raycast from the look-at target toward the camera against that one
   layer. Small, separate, presentation-only.

5. **Facility damage.** `17` §8.1's 76 destructible structures, each paired 1:1 with a wreck spawner and a
   `*_DemolitionFX` prefab, are the data for making a crash destroy the building too. Note `17` §10 item 4:
   the `661100F7` payload (impact tolerance, mass, repair cost are the obvious candidates) is located but
   not decoded — another workshop milestone, and the one that would let a building's own authored impact
   tolerance decide the outcome instead of a constant.

6. **Tighter vessel volumes** — capsules along a part's axis, or several spheres per part. The seam is a
   list, so adding entries needs no contract change. Largely superseded by §2 if that lands.
