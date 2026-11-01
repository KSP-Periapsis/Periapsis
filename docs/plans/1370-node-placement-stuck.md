# 1370: manoeuvre node placement sometimes does nothing

**Fixes:** owner report 2026-11-01 ("sometimes, at random, i cannot set a node, no warning, until i warp and stop warp").

## Problem
In the map, a click on the orbit line sometimes places no node and shows nothing, until the player warps and stops.

## Investigation
- Every sim refusal (`TryAddManoeuvreNodeAtUt`, `ManoeuvrePlan.TryAddNode`) returns a reason, and `ManoeuvreEditor.AddNodeAt` posts it.
- Not the plan 1340 threshold (the owner was on an older build).
- Test `NodePlacementAfterFreeBurnTests`: a hand burn on physics (throttle 1 for 10 s, then cut), the path sampled every frame; the own pick path exists every frame and a node is accepted 101 of 101 times. The sim side does not stick after a free burn.
- The sticking is therefore in the head's click handling. Three paths dropped a click on the path with no message: a release that ended a node drag (a lost release leaves the drag state), the second click of a double click, and a press-release with pointer movement. The popup's "Add manoeuvre node" button, when disabled for a facility/commnet refusal, gave the reason only as a tooltip.
- Root cause NOT proven: no run reproduced the stuck state.

## Outcome
Every dropped click over the vessel's own path logs and posts a reason toast; the facility refusal also posts a toast when the path menu opens.
