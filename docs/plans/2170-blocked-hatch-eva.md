# Plan 2170: Go EVA through a hatch that other parts block

**Status:** done on branch `2170-blocked-hatch-eva`.

## Problem

Owner, 2026-12-04, with a screenshot: a crewed pod with two Modular Girder Segments (`trussPiece1x`, an open lattice) radially attached over its hatch, and "still able to EVA with blocked door". In the original game the person stays inside and is told "Hatch is obstructed".

## Cause

Plan 1488 made `GoEva` refuse when the exit point is blocked by the craft's own parts, but it asked the question at the wrong place. `AirlockExit` (plan 362) first slides the exit point out along the hatch's way out until a person's sphere stands clear of every part box (up to 4 m). `EvaExitBlocked` then asked "is that point within 0.9 radius of a part box?", which is false by construction: the slide had just moved it clear. A girder over the hatch was walked through. The ladder start (plan 420) never asked the question at all (`checkOwnParts` is false there), and every stock pod has a ladder.

The crew transfer window (plan 758) asked the right question (the point just outside the hatch against the other parts' boxes, `HatchBlocker`), so a girder over a hatch already read blocked there and nowhere else. The girder's box is not the problem: its drag-cube box is a solid 0.65 x 1.13 x 0.65 m block around the lattice (stock; the same in the modded install), which holds the probe point.

## Fix

`GoEva` now asks `HatchBlockerAt` (the 758 probe: the hatch point plus the person's radius and 0.05 m out along the way out, against every other part's box) before anything else, on the hatch path and the ladder path alike. One function serves the Go EVA and the crew transfer (`DemoFreePlaySession.Transfer.cs`), so the two cannot disagree again. `CrewTransfer.HatchBlocker` takes an optional margin (`DemoFreePlaySession.HatchProbeMarginMetres`, 0: the rule is not made stricter than plan 758's). The ground check of plan 1488 and 1493 is unchanged.

## Outcome

- Unit test `Airlock362Tests.A_part_over_the_hatch_keeps_the_person_inside_and_a_part_on_the_far_side_does_not` (synthetic boxes): fails before the fix (the person walks out), passes after; the far-side frame still lets the person out.
- Install-backed `EvaHatchObstruction2170Tests` (one girder over the hatch of each of the 23 crewed parts with a hatch, placed with its end on the hull at the hatch and its length along the way out): Go EVA refused 0 of 23 before the fix, 23 of 23 after, in the stock install and in the modded install. With nothing attached, 0 of 23 hatches read blocked.
- Stock craft survey (59 crafts of `Ships/VAB` and `Ships/SPH`, 54 crewed hatches): 5 read blocked (9 %), the same count as the crew transfer window's rule gave before this plan; all five are the Mk1 crew cabin, whose hatch is on its end face and is covered by a part stacked there (Slim Shuttle 2, Albatross 3, Skywinder AE1, Velociteze). Before the fix Go EVA let all five out; now it refuses them. This is at the edge of the 10 % bound and is the thing to look at if the owner reports a stock aeroplane cabin that cannot be left (the box is a drag-cube extent, so it may be wrong in both directions, as plan 758 says).
- Harness (`-harness pad-idle`, `PERIAPSIS_HARNESS_EVA=3`, full mod set through the native host, ReStock and ReStockPlus included, pad): a Mk1 pod with a girder over the hatch: before the fix `go EVA: ok`, after `go EVA: hatch obstructed`; a Lander Can with a girder over the hatch: after, `hatch obstructed`; the pod alone: `ok`.
- Known limit: the owner's craft and parts were not seen; the repro is the stock girder on stock and modded pods. A mod part whose box is smaller than its collider would still read clear.
