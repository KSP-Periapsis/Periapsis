# 499-hinge-step-3.md - A moving hinge's body-frame list and link motions without a copy per step

**Status:** DONE (2026-10-22). Shared `sim/` and the Godot head (Unity frozen, ADR-017). **Branch:** `497-hinge-step-3` (taken as 497, renumbered 499 at merge). Owner pre-approved. Continues plan 476 (`476-hinge-step-2.md`, "Not done").
**Fixes:** narrows the known-bugs entry "A moving servo on a large craft still costs about +1 ms and 0.45 MiB a step on 600 parts" (the body-frame list rebuild and the per-part link dictionary are deleted from it; what is left is rewritten there).

## Goal

A servo that moves 20 of 621 parts should not rebuild a list of every part for the aero sample, nor a dictionary entry per carried part, each step.

## Solution

- **Body-frame view** (`sim/Craft/BodyFramePartList.cs`). `ToBodyFrameAboutCom` on a `PartBlockList` returns a read-only view of the assembly blocks about the centre of mass: no part is copied. A part's body-frame rotation does not depend on the centre of mass, so it is made once per assembly block (`ConditionalWeakTable` keyed by the block array) and lives as long as the block; a servo's step replaces only the blocks of the moved parts, so the blocks it left keep their rotations. The position is `AssemblyToBodyPosition(position - centreOfMass)` taken on read: the same two calls the whole conversion made, so a part reads as the same bits. A plain array list (no servo has moved yet) still takes the earlier conversion.
- **Link motion map** (`sim/Aero/LinkMotionMap.cs`). Which parts hang on which link is fixed for the rig, so it is made once per rig (`CarriedBy`, held beside the rig in the session); a step makes only the motion of each moving link (an array of at most the rig's links). A read answers as the earlier per-part dictionary: the first moving link's motion, the others in `Outer` in rig order (made once per part per step).
- **Check.** `RoboticsPerf469Tests` (`VerifyPoseCaches`) passes; `HingeStep497Tests` asserts the view's parts equal the whole conversion bit for bit (1, 33, 621 parts, after parts moved) and the map's answers.

## File changes summary

| File | Change |
|---|---|
| `sim/Craft/BodyFramePartList.cs`, `sim/Aero/LinkMotionMap.cs` | New |
| `sim/Craft/PartBlockList.cs` | Modify: internal block accessors |
| `sim/Presentation/DemoFreePlaySession.cs`, `DemoFreePlaySession.Rotors.cs` | Modify: `ConvertToBodyFrame` returns the view for a block list; `BuildPartLinks` builds the map |
| `tests/Periapsis.Sim.Tests/HingeStep497Tests.cs` | New |
| `docs/plans/known-bugs.md` | Modify |

## Verification

| Check | Result |
|---|---|
| Alloc, one hinge moving, 600 parts + 20 hinges (`RoboticsPerf469Tests`) | 558 KiB a step, against 830 before (365 at rest) |
| Wall, moving over rest | +2.0 ms in the run taken; the machine was shared with other agents' runs and timings swung by 1 to 2 ms, so no time claim is made; allocation is the stable number |
| Pose caches equal a rebuild | `VerifyPoseCaches` in `RoboticsPerf469Tests`, passed |
| Tests | `dotnet test Periapsis.sln` (see the merge report) |

## Not done

Launch-distance harness runs (Kerbal X 3896.5029 m, CPU Test 600 2587.3252 m) were not repeated here: no Godot harness run; the bit-equality of the view and the map is asserted by test instead.

## Outcome

See the merge report.
