# 474-hinge-pose-perf.md - A moving hinge changes the caches of its subtree, not of the craft

**Status:** DONE (2026-10-21). Shared `sim/` and the Godot head (Unity frozen, ADR-017). **Branch:** `473-hinge-pose-perf` (renumbered 474 at the merge: 473 was taken while it ran). Owner pre-approved the plan and the delegation. Builds on plans 401 (list lineage), 432 (servo poses), 456 and 468 (per-definition reads) and 469 (the measurements).
**Fixes:** narrows the known-bugs entry "A moving servo on a large craft rebuilds every cache that reads the poses" (+4 to +5 ms and 2.5 MiB a step); what is left is the same entry's new text (+1.3 ms, 0.9 MiB).

## Goal

A servo that moves 20 of 621 parts costs what those 20 parts change, not what the craft is: the caches that read part poses (drag occlusion, hull points, electrical snapshot, deploy cubes) follow the pose change by updating the entries of the parts that moved, and give what a full rebuild gives.

## Problem

Plan 469 measured one moving hinge on the 600-part craft at +4 to +5 ms and 2.5 MiB a step over the same craft at rest. A servo replaces the part list, and every cache keyed by the list rebuilt whole: cube overrides 0.98 ms (the deploy cubes, which read no pose), drag occlusion 0.89 (0.4 of it labels, 0.16 reductions, 0.13 contacts), the hull points 0.42 (every corner of every part against 26 directions), the electrical snapshot 0.42 (522 KiB, to read the axes of panels the craft does not have).

## Solution

- **One list, one pose diff.** `CommitFreshPrimaryParts(..., posesChanged: true)` computes the indices whose `LocalPose` differs (`PoseChangedIndices`) and hands the old list's caches to `FollowPoseChange` (`DemoFreePlaySession.cs`). A cache follows only when it stands for the list the servo replaced; any other cache is measured on its next use as before.
- **Drag occlusion** (`sim/Aero/DragOcclusion.cs`): `Compute` is split into the pieces that `Update` reuses (`ChooseCube`, `ContributionOf`, `AssembleReductions`, `StackContactAlong`) and keeps what it worked from in a `DragOcclusionState` (the contacts, which contacts each part is an end of, each part's cube and label, each contact's contribution). `Update` chooses the cube again for the moved parts, their contact neighbours (the fairing node reads a neighbour's position) and the servos whose travel fraction changed, measures again only the contacts at a part whose pose or cube changed, and adds the reductions up again in contact order when a contribution changed (so the sums round as the one-pass build did). The centre-of-pressure and lift offsets and the no-body-lift set (they read part names only) are kept; the fairing and bay enclosures (they read every pose against a shell) are measured again, and skipped when no part is a fairing or a bay.
- **Hull points** (`sim/Physics/SupportPointCache.cs`, new): the corners are kept in the assembly frame with the best corner per direction for blocks of 32 parts; a pose change rescans the blocks of the moved parts, a mass change (the centre of mass moves, the corners do not) rescans nothing, and the points are read with the centre of mass taken off. The winner of a direction is now chosen on the corner before the centre of mass is taken off, the first in part order on an exact tie, so a cache brought along by updates and one built from scratch (a resumed flight) agree to the bit. Which of several tied corners of a face a direction takes was decided by rounding before (a 1 ulp noise); it is the first in part order now (`HullContact105Tests` no longer counts the wheel's tied corners).
- **Electrical snapshot** (`EcPoolSnapshot.WithPartPoses`): only a solar panel reads a pose, so only moved panels get new axes; the rest is shared. A craft with no panel keeps its snapshot.
- **Deploy cubes** (`DeployCubeOverrides`): keyed by the list's lineage root; they read names, ids and deploy states, never poses or masses.
- **Check** (`DemoFreePlaySession.PoseCaches.cs`): `VerifyPoseCaches(out compared)` measures the drag occlusion, the hull points and the panel axes from scratch and lists every difference from what the session holds.

## File changes summary

| File | Change | Rationale |
|---|---|---|
| `sim/Aero/DragOcclusion.cs`, `CargoBayAero.cs` | Modify | `ComputeState`, `Update`, `DragOcclusionState`; `AnyBay` |
| `sim/Physics/SupportPointCache.cs` | New | blocked best corners per direction |
| `sim/Physics/VesselCollisionShape.cs` | Modify | `SupportPoints` through the cache |
| `sim/Resources/EcPoolSnapshot.cs` | Modify | `WithPartPoses` |
| `sim/Presentation/DemoFreePlaySession.cs`, `.Eva.cs` | Modify | `FollowPoseChange`, hull cache, deploy cubes by lineage, scopes `pw.co.*` |
| `sim/Presentation/DemoFreePlaySession.PoseCaches.cs` | New | `VerifyPoseCaches` |
| `tests/Periapsis.Sim.Tests/SupportPointCache474Tests.cs` | New | the cache equals brute force and a rebuild from scratch, to the bit |
| `tests/Periapsis.Sim.Tests/RoboticsPerf469Tests.cs`, `HullContact105Tests.cs` | Modify | two equality tests against a full rebuild (the 600-part craft with 6 hinges, the install's robotics craft); wider profile print; the tie assertion |
| `docs/plans/known-bugs.md`, `robotics/08-performance-and-verification.md` | Modify | numbers |

## Verification

| Check | Result |
|---|---|
| Pose caches equal a full rebuild | `RoboticsPerf469Tests`: the 600-part craft with 6 hinges, a hinge swung three times (331 re-posed steps), every fifth step the held drag occlusion, hull points and panel axes equal a rebuild from scratch, to the bit, with at least two of the three caches compared each time; the install's `Val-Thopter` (108 re-posed steps) |
| Support points | `SupportPointCache474Tests`: equal to an independent brute-force scan for 1 to 321 parts, equal after 60 rounds of pose updates (runs of parts, a lone part, none, with mass changes between), equal on a grid of tied boxes, within 1 nm of the old rule |
| Cost (A/B, `RoboticsPerf469Tests`, same machine, origin/main and the branch run in turn) | one hinge moving on 621 parts: +4.7 ms and 2,512 KiB a step before, +1.4 ms and 903 KiB after; 20 hinges moving: +5.2 ms and 2,516 KiB before, +1.3 ms and 905 KiB after; 20 servos at rest unchanged (0.03 ms in the robotics code, 361 KiB) |
| Flights unchanged | harness `launch` of Kerbal X 3896.5029 m and of the 600-part craft with a stage every 2 s 2587.3252 m, both equal to plan 469's readings; `editor-robotics` passes; `kal` steps ok |

## Risk / trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| A cache that follows could drift from a rebuild | High if it did | the equality tests and `VerifyPoseCaches`; every follow path checks it stands for the replaced list |
| Hull points differ from before by the tie rule | Low | points move by an ulp at most (1 nm asserted), and equal between a running flight and a resumed one |
| Fairings and bays are measured again on every pose change | Low | skipped for a craft with none; a craft with one pays one pass over its parts |

## Not done

The part list copied twice per step, the centre of mass and inertia over the new list, the ground clearance of a landed craft: in `known-bugs.md` with numbers and directions.

## Outcome

See the merge report.
