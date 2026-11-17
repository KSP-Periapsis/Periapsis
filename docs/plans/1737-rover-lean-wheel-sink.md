# 1737-rover-lean-wheel-sink.md — a leaning rover's tyres sink into the ground

**Status:** implemented in branch `1737-tipped-wheel-in-ground` (2026-11-17); see the task doc for the checks and the open points.
**Branch:** `1737-tipped-wheel-in-ground`
**Fixes:** nothing in known-bugs (the file had no entry on this symptom on 2026-11-17).

## Problem

A TR-2L rover that leans on its wheels sank its tyres into the ground. Each wheel had one zero-width cast, on the wheel's cast line, and the wheel
parts were left out of the vessel's hull. A tyre is about a metre across, so once the rover leans, the low shoulder is off that line: the cast finds
no ground for the shoulder, the wheel's centre can sit clear of the ground, and the shoulder goes below the surface.

Measured on the owner's quicksave (copied to a scratch folder, not in the repo, not read by any test):

| State | Rest tilt | Note |
|---|---|---|
| `origin/main` | **53.3 deg** | 3 wheels in contact; centre compressions 0.0023, 0.0393, 0.0216 m; the other 3 in the air |
| Partial fix (owner's measure, drag-cube width 1.0 m) | 32.8 deg | the shoulder still 0.14 m past travel; the width was the whole part's box, which is wrong |
| This branch | **0.37 to 0.42 deg** (upright) from frame 65 on | all six wheels in contact, compressions at rest 0.0175 to 0.0318 m |

## Decisions

1. **Tyre width from the model, not the drag cube.** The drag cube is the whole part: the bracket, the arm and the tyre (a 1.0 m box for a
   TR-2L wheel). The width is read from the part's support hull (`_partHullPoints`, the render mesh's support points, the same points the hull and
   plan 541's contact use): the points at or beyond 0.85 times the wheel radius from the spin axle are the tyre, and the least and greatest
   coordinate of those along the axle are its faces (`Periapsis.Data.Parts.TyreFaces`). The spin axle is the part's X, or Z when `SpinAboutZ`
   (`PartPoseRules`). The result is memoised per hull array. A part with no readable model has no width and keeps its single cast.
   There is no width in the wheel module config (`WheelSpec` has radius, travel and collider name only), so the config route was not taken.
2. **Each tyre shoulder is cast too.** A tyre with a width has three candidate points per substep: the centre (as before), and the two faces along
   the axle. Each shoulder has its own short cast from the anchor moved along the axle, on its own plane (computed once per outer step, as the
   centre's is). The wheel rests on the deepest candidate, which feeds the same spring and damper as before. Ties keep the centre
   (`ShoulderTieMetres` = 1e-9 m), so on flat ground upright the contact is unchanged.
3. **Acceptance from the quicksave.** At rest after the fix the rover is upright; each wheel's compression is its upright sag (0.0175 to 0.0318 m).
   No shoulder is deeper than that wheel's sag plus 1 cm, because the rover no longer rests tipped.

## Open points (not changed here)

- **Frame of the tyre centre.** The hull points carry the part's MODEL block offset (plan 890); the drag cube does not. On the quicksave's
  wheel the faces are at -1.745 and -0.498 m along the axle from the part origin (tyre centre -1.12 m), while the cube's X range is -1.007 to 0.
  The centre cast (anchor) stays on the part origin's line, as it did before. Moving the cast line to the tyre centre would change where upright
  wheels push, so it needs the owner's decision (the brief said upright driving unchanged). Until then the tyre faces are measured from the cast line.
- **Shoulder depth on the quicksave** was not measured separately: the dump reads the contact's compression, which after the fix is the deepest
  candidate. The rest tilt and the compressions above are the measured numbers.
- **Cost.** A tyred wheel now makes three casts per outer step instead of one. Not measured in ms per frame; a harness run is a follow-up.

## Test

`tests/Periapsis.Sim.Tests/TyreShoulderContactTests.cs`, built in code (a four-wheel test rover, the driving tests' fixture, and a tyre rim given as
support points). It leans the rover 30 degrees about the first wheel's forward axis, pivoting on that wheel's anchor, and checks that one step later
the wheel's compression is its deepest tyre point's, then that the rover settles below 53.3 degrees with no shoulder past sag plus 1 cm.
On `origin/main` it fails with "Wheel 0 is not in contact, but its tyre reaches 0.0749 m into the ground" (centre at -0.038 m, the high shoulder at
+0.077 m); on this branch it passes.
