# Plan 1721: a breakable deployable meets the pad at its box, not at its bounding sphere

**Fixes:** the open entry in `known-bugs.md` on `experimental-native-modssupport` ("A Near Future deploying blanket arm destroys the craft at launch in the part sweep"). The entry is removed from that branch when it is merged.

## Problem

A craft carrying Near Future's `nfs-panel-deploying-blanket-arm-1` (a `ModuleDeployableSolarPanel`, `isBreakable = true`, `crashTolerance = 5`) was destroyed on the pad at launch in the part sweep. Without the arm the same craft passes.

Measured with an install-backed diagnostic on the modded install (no `PartDatabase.cfg`), the arm alone spawned on the pad:

| Measure (metres below the centre of mass, along the pad's up) | Value |
|---|---|
| Drag-cube box (`DragCube` extent, mesh box fallback) | 11.447 |
| Mesh hull support points (lowest) | 11.447 |
| Pad rest (`PadRestClearanceMetres`, box) | 11.447 |
| Collision sphere (`GetVesselCollisionSpheres`, the bounding sphere of the box) | 16.084 |

The box is 12.86 x 14.43 x 13.73 m and its centre sits 4.23 m below the part origin. The box and the hull agree, so the spawn (plan 095) is right: the craft is placed with its centre 11.447 m above the deck. The bounding sphere is the outlier. Its radius is half the box diagonal (11.86 m), so it reaches 4.6 m below the box bottom along the pad's up.

The impact cascade (`ResolveImpactCascade`, `ImpactResolution.Resolve`) takes the per-part collision spheres. It therefore treats the arm's lowest point as 4.6 m lower than the arm really is. The arm is the lowest layer and has the lowest crash tolerance (5 m/s), so the cascade breaks it at the first touch that the sphere reports, with the closing speed of that sphere, while the real arm is still in the air or the hull has not yet met the deck. The brief's "closing 5.31 vs tolerance 5.00" is that cascade.

Ruled out by measurement: the pad deck footprint (10 m). The lowest hull support points sit within 6.7 m of the pad axis, well inside the deck. The spawn height (the rest radius is deck plus 11.447 m, as the box says). The contact decision (`contact step`, `HullContactCount` 1 to 2 with the arm alone: the arm-alone craft also sinks slowly on the deck, which is a property of a single 13 m box standing on two corners, not of this defect, and is not fixed here).

## Solution

- The cascade meets a breakable deployable part at its box's lowest point along the impact normal, as a radius-0 point. The point is the box centre (position plus the cube centre turned by the rotation, flipped for a mirrored part) minus the box's support along the normal (`VesselCollisionShape.BoxSupportAlong`: the half sides projected on the normal). `VesselCollisionShape.BoxLowestPoint` does this for one part. This is the same box rule as `BoxClearanceBelowCentre` (plan 095), so the cascade, the pad rest and the hull now measure one shape.
- The gate is a breakable deployable (`DeployableResistance` is not null). Other parts keep their bounding spheres. A first version applied the rule to every part with a box, and it changed the stock crash-breakup test (`GroundCrashBreakup729Tests`, a plane into flat ground: the cascade found no closing part). Stock parts' cascades are tuned on the bounding spheres, so they are not changed here.
- Nothing else moves: the spawn, the pad rest, the hull, the ground contact and the facility sweep (which narrows by the box already, plan 737) are unchanged.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Physics/VesselCollisionShape.cs` | Modify | `BoxSupportAlong` and `BoxLowestPoint`: the box rule for one part, as a point. |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | `ResolveImpactCascade` meets a breakable deployable at its box point; `PrimaryPartBoxesByInstanceId` collects the primary's boxes. |
| `tests/Periapsis.Sim.Tests/DeployablePadRestTests.cs` | New | Regression: the arm's cascade point is its box bottom (11.445 m), more than 4 m above its sphere bottom; the support along the normal for the arm, and for the arm turned 90 degrees. |
| `docs/plans/1721-deployable-arm-impact-point.md` | New | This plan. |
| `docs/plans/1721-deployable-arm-impact-point-task.md` | New | Task document. |

## Implementation Order

1. The box helpers in `VesselCollisionShape` (no behaviour change until called).
2. The cascade in `DemoFreePlaySession.ResolveImpactCascade` with the deployable gate.
3. The regression test, then the targeted tests (the impact, breakup, crash, rest and touchdown classes).

## Verification

- Regression: `DeployablePadRestTests` (three pure tests, no install needed). Before the fix the test does not compile (the helper does not exist), which is the honest pre-fix state of the code it pins; the value it pins (11.445 m box bottom, 16.09 m sphere) is the measured one above.
- Targeted: impact, cascade, breakage, crash-breakup, rest-rule and lowest-part-touchdown classes, all green. The quick tier (`Tier!=Install&Tier!=Slow`) is run by the agent.
- Sweep: the sweep with the arm (the experimental branch, with `PartDatabase.cfg` copied in and without it) was not run here: the sweep harness lives only on `experimental-native-modssupport`, and the arm's failure was a cascade at launch. This is reported as not verified.
- Build: `sim` and `godot` build with no new warnings.

## Risk / Trade-offs

- A breakable deployable's cascade now reads its box instead of its sphere. For a flat panel the sphere and the box differ little, so the change is small there; for the arm (cube-like, off-centre) it removes the 4.6 m phantom reach. Other breakable deployables (antennas, radiators) also switch, and their cascades change by the same measure.
- The gate is by breakable deployable, not by geometry. A stock part with a bounding sphere far past its box is still a sphere; that is a known gap, recorded below.
- The single-part arm still sinks slowly on the deck (its two lowest corners carry it). That is a contact-dynamics question about a single 13 m box, not part of this fix.

## Future Enhancements (optional)

- Use the box rule for every part's cascade sphere, once the stock crash and breakup tests are re-tuned on it (the plane test flipped with the first version).
- A multi-sphere cover (`DeployableBreakage.CoverSpheres`) for large cube-like parts, if the point is not enough for a breakage of a whole part.
