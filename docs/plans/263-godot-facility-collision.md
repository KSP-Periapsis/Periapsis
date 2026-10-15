# 263-godot-facility-collision.md — Facility collision without a physics engine (Godot step 2, part C)

**Status:** DONE with one parity number outside its limit (2026-10-15): the Aeris 4A nose-wheel load differs 1.0 to 1.6 kN between heads (see Outcome). Collision world, probe and classification are in `sim/` and `data/`; Godot runs them; Unity keeps PhysX and a shadow run shows the two agree.

## Goal

A craft in the Godot head stands on the pad deck, rolls on the runway, and hits buildings exactly as in the Unity head,
and the contact numbers agree between heads. Done by giving `sim/` its own facility collision world and contact probe,
so the head (and a headless run) needs no physics engine for it. Closes roadmap step 2 (`docs/plans/godot/README.md`).

## Problem

- Facility contact is measured in Unity by `unity/.../VesselCollisionProbe.cs` with PhysX ray and sphere casts against
  colliders built by `SpaceCenter/FacilityCollisionBuilder.cs`. The algorithm — wheel/leg suspension rays with a lead ray
  (`QueryContactSurfaces`), hull-point down rays (`QueryHullSurfaces`), swept collision spheres from the last clear pose with
  push-back (`MeasureAndReport`), the support sphere cast (`QuerySupportSurface`), roof vs ground classification, touched
  facility reporting, the "site posed for this clock" guard — is game logic. Only the cast primitive is engine.
- Ground/structure classification (`IsGroundSurfaceNode`, `IsGroundSlabBox`, `IsRunwaySlabNode`) and authored-vs-fallback
  collider choice also live in the Unity builder.
- The Godot head has none of it: `FacilityCollisionReady` stays false, so the craft rests on the terrain contact. Plan 262
  measured the Aeris 4A's lowest vertex 0.93 m below the runway surface.

## Solution

- **`data/Scene`: facility collision classification.** Which nodes give collision (authored collision mesh, mesh-collider
  flag, fallback visual mesh, primitive box colliders) and which are ground surfaces, moved from `FacilityCollisionBuilder`.
  Unity's builder calls it, so both heads agree on the set.
- **`sim/` collision world.** A static, body-fixed collision set: triangle meshes and oriented boxes, each with a facility
  identity and a ground tag, in a BVH. Queries: nearest ray hit (point, normal, shape) with an "upward-facing only" filter,
  sphere cast, and closest-point for overlap. Double precision, no engine types. Built from the same facility data and the
  shared site frame (plan 262), so it sits where the sim already thinks the site is; it co-rotates by being body-fixed.
- **`sim/` facility contact probe.** The Unity probe's algorithm moved verbatim onto the collision world, run by the session
  after each step (same ordering argument as Unity: after `Session.Step`). It reports to the session through the existing
  calls (`ReportContactSurfaceHits`, `ReportRoofPlane`, `ReportHullSurfaceHits`, `ReportFacilityContacts`,
  `ReportSupportingSurface`, touched facilities) and sets `FacilityCollisionReady`. Tunables keep Unity's defaults.
- **Heads.** Godot builds the world at boot from the site data and enables the sim probe. Unity keeps its PhysX probe in this
  plan (primary head, proven); a Unity harness method also builds the sim world and runs the sim probe *in parallel without
  reporting*, logging both results, so agreement is measured before any switch. Switching Unity is a future step.
- **Aeris below the runway.** Re-measure after collision is live. If the gear mesh still dips below the runway, record it
  for step 3 (wheel suspension posing) rather than fixing it here.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Scene/FacilityCollisionClassification.cs` | New | Shared collider set and ground tags |
| `sim/Collision/FacilityCollisionWorld.cs` (+ BVH, shapes) | New | Engine-free casts |
| `sim/Collision/FacilityContactProbe.cs` | New | Probe algorithm |
| `sim/Presentation/DemoFreePlaySession*.cs` | Modify | Run probe when a world is attached |
| `unity/.../SpaceCenter/FacilityCollisionBuilder.cs` | Modify | Use classification |
| `unity/.../PeriapsisHarness.cs` | Modify | Shadow-run comparison |
| `godot/Scripts/Boot.cs`, `SpaceCentreNodes.cs`, `Harness.cs` | Modify | Build world; parity scenario |
| `tests/…` | New | Casts, probe, classification |

## Implementation Order

1. Classification in `data/`; Unity builder repointed; offline compile.
2. Collision world + casts with tests.
3. Probe moved onto it; session wiring behind "world attached".
4. Godot builds the world; harness `contacts`.
5. Unity shadow-run comparison via MCP.
6. Sync, docs, roadmap step 2 closed.

## Verification

- **Unit (independent values):** ray onto a unit box face and a tilted triangle: hit point and normal by hand. Sphere cast
  along an axis into a box: distance = gap − radius. Upward filter rejects a wall. BVH result equals brute force over all
  shapes for 10,000 random rays on the real facility set.
- **Probe:** a craft resting on a flat ground-tagged slab reports support at the slab radius; a sphere swept into a wall gives
  push-back equal to penetration; a roof hit is classified roof.
- **Parity (the step-2 "done when"):** Kerbal X on the pad and Aeris 4A on the runway: `DescribeContacts`/contact radius and
  wheel loads from the Godot head vs the Unity head, within 1 cm and 2 % (or report the numbers). Unity shadow-run: sim probe
  vs PhysX probe on the same frames, per field.
- **Behaviour:** Godot `launch` (Kerbal X) still clears the pad and reaches the same 30 s altitude within 1 m; Aeris runway
  roll for 20 s at full throttle stays on the runway.
- **Regression:** `dotnet test`; Unity offline compile; Unity behaviour unchanged (it still uses PhysX).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Cast semantics differ from PhysX (back faces, initial overlap) | High | Shadow-run comparison; document each difference |
| CPU cost of sweeps on big meshes | Medium | BVH; measure ms per step in the harness |
| Godot launch number changes once facility contact is live | Expected | Report old and new; compare with Unity's `launch` instead |

## Future Enhancements

1. Switch Unity to the sim probe once the shadow-run agrees; delete the PhysX probe.
2. Headless harness runs with facility collision.

## Outcome

Built and measured 2026-10-15. `dotnet test Periapsis.sln`: Data 920 passed (897 before, +23), Sim 2479 passed (2462 before, +17). Plugins
synced; Unity offline compile (C# 9, real Unity DLLs) 0 errors, and the new harness methods answered over MCP (Editor on the new assembly,
checked by timestamp and by calling `DescribeContactParity`). Godot build: 24 warnings with `--no-incremental`, the same as before, none in a
new file.

**What is where.** `data/Scene/FacilityCollisionClassification` (which nodes give collision, ground tags, the paved-slab box test; the Unity builder
calls it), `sim/Collision/` (`FacilityCollisionWorld`: single-sided triangles and boxes in a BVH, ray with a facing filter, sphere sweep, closest
point; `FacilityCollisionWorldBuilder`: ObjectNode trees plus the site frame to body-fixed; `FacilityContactProbe`: the Unity probe's algorithm),
`DemoFreePlaySession.AttachFacilityCollision` (runs the probe after `Step`, sets `FacilityCollisionReady`). Godot: `SpaceCentreNodes` builds the
world while it builds the facilities; `Boot` holds a launched craft at its spawn point until the world is attached (waited 1.5 to 1.9 s per run),
attaches it, and the `contacts` scenario reports. Unity: `FacilityShadowRecorder` + `PeriapsisHarness.FacilityShadowRun`,
`DescribeContactParity`; `VesselCollisionProbe` only stores what it reported (diagnostics), its behaviour is unchanged.

**Collider set.** 318 shapes, 156,871 triangles in Godot and in Unity's shadow world (156,870 in the unit test, whose pad position is
approximate: one near-degenerate triangle falls the other way). Per facility the sim's collider count equals what Unity logs ("SC: collision for
'X': N authored", Editor.log, before and after the builder moved onto the classification, identical): LaunchPad 77, FlagPole 3,
AstronautComplex 2, Crawlerway 1, VehicleAssemblyBuilding 68, TrackingStation 23, SpaceplaneHangar 53, Runway 11, ResearchAndDevelopment 54,
MissionControl 2, Administration 16 (asserted in `RealSet_Census_AndBvhEqualsBruteForce`). The install has 65 capsule colliders (LaunchPad 26,
VAB 15, SpaceplaneHangar 16, R&D 6, FlagPole 2) and no sphere colliders: capsules are tessellated (16 sides, 4 rings per cap, inside the true
capsule by 2 % of the radius at most).

**Casts.** Hand-value tests: ray onto a unit box top face (distance 2.5, point, normal), ray onto a tilted triangle (distance 5, normal
(0,-1,1)/sqrt 2, back face finds nothing, clockwise winding flips the face), ray from inside a box finds nothing, sphere into a box face travels
gap minus radius (3.75), sphere past a box edge touches the edge (travel 5 - 0.5 - sqrt 0.75, normal (0.5, sqrt 0.75, 0)), a sphere overlapping a
shape at its start ignores it, the facing filter refuses a wall and keeps the floor, closest point 1.5. BVH equals brute force: 10,000 random
rays (2,521 hit) and 400 sphere sweeps (52 hit) over the real set, every one identical in hit/miss, shape and distance (1e-9 m); plus 2,000 rays
and sweeps over a random triangle soup. The real-set test takes about 36 s (the brute-force side runs rays across cores). Probe tests: a
non-ground slab under the craft is reported as support at its top radius (within 1 cm); a ground slab gives no support (`null (path 3)`) but
the hull points find it, not as roof; hull points over a non-ground slab are roof; a sphere swept 1.0 m into a wall whose face was 0.4 m away
pushes back 0.6 m (1e-6); a ground slab in the way is not an obstacle; an attached world runs after `Step` and marks the collision ready.

**Re-measured gaps (Godot `site` scenario).** Kerbal X pad deck gap 0.1208 m (unchanged: the pad deck is a sim-side plane the probe does
not replace, and the install's marker is 0.12 m above its deck). Aeris 4A lowest vertex 0.9694 m below the runway (0.9266 m before): the wheels
are now on the slab (`col_End09_Mesh`, contact radius 600067.507 m) but the head still draws them without suspension posing, so the mesh dips
the same 0.9 m. Recorded for roadmap step 3. The `site` scenario still exits 1 for the same two checks.

**Head parity (Kerbal X on the pad, Aeris 4A on the runway; Godot `contacts`, Unity `DescribeContactParity` over MCP after the site was built;
limits 1 cm and 2 %).**

| Quantity | Godot | Unity | Difference | Within |
|---|---|---|---|---|
| Kerbal X contact radius | 600077.4929 m | 600077.493 m | 0.1 mm | yes |
| Kerbal X vessel radius, load | 600077.4929 m, 0 wheels | 600077.493 m, 0 wheels | 0.1 mm | yes |
| Aeris contact radius | 600067.5071 m (10 s), 600067.5073 m (2 s) | 600067.507 m | 0.3 mm | yes |
| Aeris vessel radius | 600069.0949 m (10 s), 600069.0997 m (2 s) | 600069.095 m (both Unity readings) | 0.1 mm (10 s), 4.7 mm (2 s) | yes |
| Aeris main wheel loads | 91,981 / 91,839 N (10 s) | 92,467 / 92,360 N and 92,787 / 92,641 N (two Unity sessions) | -0.5 % / -0.6 % and -0.9 % / -0.9 % | yes |
| Aeris main wheel loads at the 2 s mark | 94,467 / 94,327 N | 92,467 / 92,360 N | +2.2 % / +2.1 % | no (not settled at 2 s) |
| Aeris nose wheel load | 5,074 N (10 s); 0 N at 2 s (not yet in contact) | 4,065 N and 3,460 N (two Unity sessions) | +1,009 N and +1,614 N | no per wheel; 0.5 % and 0.9 % of the weight |
| Aeris total load | 188,893 N (10 s) | 188,891 N and 188,888 N | +2 N and +5 N | yes |
| surface each wheel stands on | `col_End09_Mesh` x3 | `col_End09_Mesh` x3 | same | yes |

Unity's own nose-wheel load moved by 600 N between two sessions (the nose settles for tens of seconds), so a per-wheel 2 % limit is below
the settling noise of one head; read the nose-wheel row as not met. At the 2 s mark the Godot plane has not finished settling (the nose wheel is
off the ground), which is why the main-wheel row at 2 s is outside 2 %; Godot's `-settle 10` is the comparable reading.

**Aeris roll, 20 s at full throttle with one stage request (Godot: settle then roll; Unity: `HoldThrottle(1)` after staging, reading taken by
the shadow recorder 20 game seconds later).**

| | Godot (2 s settle) | Godot (10 s settle) | Unity |
|---|---|---|---|
| Distance from End09 | 1,604.3 m | 1,602.6 m | 1,611.4 m |
| Offset from the End09-End27 centreline | +0.431 m | +0.123 m | -0.123 m (+ is left of the heading) |
| Velocity heading | 89.921 deg | 89.940 deg | 89.969 deg |
| Ground speed | 201.8 m/s | 201.7 m/s | 202.3 m/s |

The plane stays on the strip in both heads (offset under 0.6 m, start offset -0.888 m in both). The body +Z axis reads 270.3 deg, the tail
direction: the nose is body -Z. In both heads the wheels leave the slab as the source after about 700 to 780 m (Godot 781 m, Unity from 704 m
with flicker before that) and ride `terrain` to the end although a slab hit is reported under a wheel on every frame; that is the existing
contact-source rule, not touched here and not investigated.

**Godot `launch` (Kerbal X, 30 s).** Altitude 3,895.4942 m, vertical speed 264.8431 m/s, stage 7 to 6, parts 73 to 70, identical before
and after facility collision went live (a craft on the pad deck is held by the sim's deck plane, not the probe). Unity's `launch`
(`Plan258LaunchParity(30)`, the same fixed 1/60 s script run synchronously): 3,895.4942 m, 264.8431 m/s, same stage and parts. 0.0000 m apart
(limit 1 m). That Unity run is synchronous, so its PhysX probe did not run; a live-frame Unity launch was recorded only through the shadow run
below. `pad-idle`: altitude 13.7079 m start and end (unchanged).

**Unity shadow run (sim probe beside PhysX, nothing reported, same frames).** Frames where the two disagree, per field, with the largest
difference found:

| Run | Frames | Site hits | Roof plane | Hull hits | Sweep contacts | Support radius | Touched facilities | Sweep hit |
|---|---|---|---|---|---|---|---|---|
| Kerbal X pad idle | 300 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| Kerbal X pad, stage + full throttle | 900 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| Aeris runway idle (two runs) | 1,200 and 1,500 | 0 (max 0.8 mm) | 0 | 0 (0.8 mm) | 0 | 0 | 0 | 0 |
| Aeris runway roll, run A | 1,700 | 18 (3.74 m, 10.7 deg) | 0 | 60 (2.1 cm, 4.8 deg) | 0 | 0 | 1 | 0 |
| Aeris runway roll, run B | 1,700 | 12 (3.32 m, 10.7 deg) | 0 | 59 (2.0 cm, 4.8 deg) | 0 | 0 | 0 | 0 |
| Aeris driven into the assembly building | 900 | 5 (2.0 cm, 9.5 deg) | 0 | 26 (2.0 cm, 9.5 deg) | 0 (1.0 mm, 0.027 deg, depth 0.2 mm) | 0 | 0 | 0 |
| Aeris wreck on the apron | 900 | 1 (1.2 cm) | 0 | 0 | 0 | 0 | 0 | 0 |

Most of the pad and idle frames compare empty against empty (a craft on the deck touches nothing the probe reports), so their zeros say little;
the runway frames carry real hits (three wheel rays and 15 to 17 hull rays each frame), and the building run has real sweep contacts (peak impact
48 m/s, parts 40 to 34). Every difference is one of four kinds: (1) a tie between coplanar neighbours at a slab seam, same point (0.2 to 0.5
mm), a different shape name (`Section4` vs `End09`, `filler_1x` vs `filler_2x`); (2) a tie between the anchor ray and the lead ray, which hit
the same plane at distances equal to float precision, so the reported point is 3.3 to 3.7 m apart (normal 0.128 deg); (3) the same shape and
the same hit, 2 cm apart at the far end of the strip (2.4 km from the pad: Unity's float world positions); (4) the same shape, a different one of
two triangles meeting at a crease of `Section3`, hence a normal 10.7 deg (hull 4.8 deg) apart at 2 to 5 mm, and once a hull point that only the
sim hit. One frame in run A has 8 `Runway` touch entries against 7. Support radius, roof plane and the swept contacts that occurred (the
building run, 1 mm and 0.027 deg) agree. Cast semantics matched by construction: front faces only, a ray from inside finds nothing, a sweep
ignores a shape it starts inside and a triangle it starts behind, triggers are hit, disabled colliders are not built. Not matched: the
engine's 16-hit cap on the non-allocating ray, and the capsule tessellation (no capsule was struck in these runs).

**Cost.** Godot, wall time of the session's probe per step: mean 0.35 ms (launch), 0.51 to 0.66 ms (pad), 1.65 to 2.14 ms (runway with three
wheels rolling); worst step 18 to 48 ms (the first steps, JIT). The hierarchy is built at attach, before the first step (the first version built it lazily and the first probe
took 630 ms; extracting the roster and building the world takes 1.2 to 1.6 s in the unit test). Unity Editor, same probe in the shadow recorder: mean 0.28 to 0.96
ms, max 4 to 40 ms; the PhysX probe's site raycasts 0.076 ms mean.

**Not run.** A Unity launch on live frames with the sim probe actually reporting (Unity still uses PhysX; switching it is the next step).
A wall strike on a capsule collider (capsules only exist in the sim world, tessellated). Per-collider ground-flag comparison in Unity (only the
counts and the shadow run's per-hit `IsRoof`/ground behaviour were compared). macOS and Linux. The Godot screenshots of the other scenarios
were not opened; `site-runway.png` was: the plane stands on the strip with the "09" marking and the buildings on the right.

**Files.** `data/Scene/FacilityCollisionClassification.cs`; `sim/Collision/{CollisionShape,FacilityCollisionWorld,FacilityCollisionWorldBuilder,FacilityContactProbe}.cs`;
`sim/Presentation/DemoFreePlaySession.FacilityCollision.cs`; `sim/Presentation/SessionDiagnostics.cs` (`DescribeContacts`);
`sim/Presentation/DemoFreePlaySession.cs` (probe call after `Step`); `godot/Scripts/{Boot,Harness,SpaceCentreNodes}.cs`; `godot/README.md`;
`unity/.../SpaceCenter/FacilityCollisionBuilder.cs`, `VesselCollisionProbe.cs` (diagnostic stores), `PeriapsisHarness.cs`, `FacilityShadowRecorder.cs`;
tests `FacilityCollisionClassificationTests` (23), `FacilityCollisionWorld263Tests`, `FacilityContactProbe263Tests` (17 in Sim), `RoofWheels115Tests`
(two fixtures made `internal`); `docs/plans/godot/README.md` (step 2 done).
