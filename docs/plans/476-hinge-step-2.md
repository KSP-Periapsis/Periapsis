# 476-hinge-step-2.md - What a moving hinge still cost per step: the list copies, the centre of mass and inertia, the ground clearance

**Status:** DONE (2026-10-21). Shared `sim/` and the Godot head (Unity frozen, ADR-017). **Branch:** `476-hinge-step-2`. Owner pre-approved the plan and the delegation. Continues plan 474 (`474-hinge-pose-perf.md`).
**Fixes:** narrows the known-bugs entry "A moving servo on a large craft still costs +1.3 ms and 0.9 MiB a step on 600 parts" (the text of what was done is deleted from it; what is left is rewritten there).

## Goal

A servo that moves 20 of 621 parts costs what those 20 parts change. Plan 474 left three costs that still read the whole craft: the part list copied twice per step, the centre of mass and inertia summed over the new list, and the ground clearance of a landed craft measured over every part box.

## Solution

- **Part list in blocks** (`sim/Craft/PartBlockList.cs`). A part is about 280 bytes, so a 600-part array is 170 KiB on the large object heap, and the re-pose and the body-frame rebase for the aero sample each made one per step. `ServoRig.Repose` now builds its list with `PartBlockList.Builder`: blocks of 32 parts (the same blocks `MassBlocks` sums), the blocks no servo touched are shared with the old list, and only the blocks of the moved parts are copied (13 KiB a step against 180 KiB). `ConvertToBodyFrame` builds its list in blocks too (the same bytes, but small arrays on the ordinary heap and not a large-object-heap array a step). `PoseChangedIndices` skips a block that two lists share, so the diff reads the blocks that were rebuilt.
- **Centre of mass and inertia** (`sim/Physics/MassBlocks.cs`). Sums per block of 32 parts in list order: `CraftAssembly.ComputeCom` and `MomentOfInertia.Compute` are now defined as the block sums added up in block order (the inertia in the expanded form `sum m r^2 - 2 c . sum m r + c^2 sum m`, which does not depend on the centre of mass and so lets a block be kept; it differs from the direct sum by rounding, 1e-10 of the value asserted). The session holds the `MassBlocks` of the primary list (`MassOf`) and brings it along with `Derive` when a servo moved some parts (a list replaced for a mass or a crew change is summed from scratch, as before), so the answer is the same bits as a from-scratch sum (a resumed flight). Every per-step reader (`pw.com-inertia`, the surface-hold inertia, `AdvanceAttitudeOnly`, the servo base reaction, the contact elements, the hull's centre, the thermal body frame) reads the held values: a step with nothing changed sums nothing (`pw.com-inertia` 0.13 ms to 0.001 at rest on the 600-part craft). `CommitFreshPrimaryParts` takes the centre-of-mass shift from the two held values and hands it to `ShiftRailsToCombinedCom` (which summed both lists again).
- **Ground clearance** (`VesselCollisionShape.BoxClearanceBelowCentre`). The answer is the largest of the parts' exact terms. One cheap pass bounds every part from its position alone (its box lies within the cube centre's length and the half diagonal of its extent) and finds the largest lower bound; the exact term (seven rotations) is taken only for the parts whose upper bound can still reach it. The result is the maximum of the same exact doubles as the all-parts scan, in any order, so it is that scan's value to the bit (asserted on random crafts and attitudes). The session passes the held centre of mass.
- **Check.** `VerifyPoseCaches` also compares the held centre of mass and inertia against a sum from scratch, to the bit.

## File changes summary

| File | Change | Rationale |
|---|---|---|
| `sim/Craft/PartBlockList.cs` | New | part list in shared blocks, builder |
| `sim/Physics/MassBlocks.cs` | New | block sums, `Derive`, scratch functions |
| `sim/Craft/CraftAssembly.cs`, `sim/Physics/MomentOfInertia.cs` | Modify | defined by the block sums |
| `sim/Physics/VesselCollisionShape.cs` | Modify | pruned clearance, optional centre of mass |
| `sim/Robotics/ServoRig.cs` | Modify | `Repose` through the builder |
| `sim/World/World.cs` | Modify | `ShiftRailsToCombinedCom` takes a known delta |
| `sim/Presentation/DemoFreePlaySession*.cs` | Modify | `MassOf`, `CommitFreshPrimaryParts`, `PoseChangedIndices`, body frame in blocks, `cm.*` scopes, `VerifyPoseCaches` |
| `tests/Periapsis.Sim.Tests/MassBlocks476Tests.cs` | New | derive equals scratch to the bit, clearance equals the scan, block list |
| `tests/Periapsis.Sim.Tests/RoboticsPerf469Tests.cs` | Modify | the check now compares one more cache |
| `docs/plans/known-bugs.md`, `AGENTS.md` | Modify | numbers, the rule |

## Verification

| Check | Result |
|---|---|
| Sums equal a rebuild | `MassBlocks476Tests`: 1 to 621 parts, 60 rounds of pose and mass edits each, the derived centre of mass and inertia equal a rebuild, `ComputeCom` and `MomentOfInertia.Compute` to the bit; inertia within 1e-10 of the direct sum |
| Clearance equals the all-parts scan | `MassBlocks476Tests`: 240 random crafts (1 to 621 parts, random attitude and up, with and without excluded names), equal to the bit |
| Pose caches and sums equal a full rebuild | `RoboticsPerf469Tests`: 600-part craft with 6 hinges, 331 re-posed steps, `VerifyPoseCaches` (now four caches: occlusion, hull, panel axes, centre of mass and inertia, at least three compared each time); the install's `Val-Thopter` (108 re-posed steps) |
| Flights unchanged | harness `launch`: Kerbal X 3896.5029 m (no stage timer), CPU Test 600 with a stage every 2 s 2587.3252 m, both equal to plan 474's readings |
| Tests | `dotnet test Periapsis.sln`: 1,397 data and 4,606 sim passed |
| Cost (`RoboticsPerf469Tests`, origin/main and the branch in turn, install and benchmark craft set) | allocation of one hinge moving: 987 KiB a step before, 830 after (365 at rest); `rob.repose` 180 KiB to 13; `pw.com-inertia` 0.13 ms to 0.001 at rest; `pw.live-mass-surface-hold` moving over rest 0.49 ms to about 0.09; moving over rest, wall: +2.3 to +2.4 ms before, +1.0 to +1.7 ms after (the machine was shared and the timings swing by 1 to 2 ms between runs of the same build; the allocation and the per-scope numbers are the stable ones) |

## Risk / trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Centre of mass and inertia differ from the old sequential sums by rounding | Low | defined by the blocks everywhere (scratch, held, resumed flight), so they agree to the bit with each other; inertia within 1e-10 of the direct sum asserted; the launch distances below |
| A held `MassBlocks` for a list that was edited in place | High if it happened | lists are replaced, never edited (the convention every list-keyed cache already relies on); the held value is keyed by the list and the extents reference, and `VerifyPoseCaches` checks it |
| Parts read through an interface indexer cost a little more than an array | Low | the block read is two loads and a copy; the per-step cost fell |

## Not done

The body-frame list is still rebuilt for every part when the centre of mass moves (every part's body-frame position is relative to it), 180 KiB of small arrays a step; the aero sample reads 0.4 ms more than at rest for the link motion of the moved parts; the thermal snapshot and the cube overrides still allocate per list. In `known-bugs.md`.

## Outcome

See the merge report.
