# 564 - The level-2 assembly building is not shadowed by its own roof

**Problem (owner, 2026-10-23).** "Level 2 VAB does not seem to have any lighting in the middle, it is a big square of shadow there."

**Diagnosis.** The oblique key light (plan 383), the one that casts at the Low level, stands at least twice the build volume's reach from the centre at 35 degrees up. At level 2 that put it at 111 m, with the room's roof top at 85.9 m (level 3: 88 m under a 90.5 m roof; level 1 and the hangar likewise too high or close). Above the roof, the roof mesh shadowed the whole interior from it: `shadowPixelFraction` of the side view 0.23 and a dark floor. The authored ceiling lamps are small-range spots, so nothing else lit the middle.

**Fix.** `EditorInterior.Finish` brings the oblique key down along its line to the build centre until it is `RoofClearance` (2 m) under `RoomTop()` (the highest room mesh bound). The bearing and aim are unchanged.

**Harness.** `editor-light` reports `anchorY`, `roomTopY`, the key lights' positions and `floorCentreLuma` (mean luminance of the floor's centre in the top-down floor view) and fails when the oblique key is not under the roof.

## Outcome

`-harness editor-light` at normal quality, level 2 (`PERIAPSIS_EDITOR_TIER=2`), assembly building: oblique key 111.4 m -> 83.9 m (roof 85.9 m); shadowed share of the side view 0.231 -> 0.060; floor centre luminance 0.358 (unchanged, the floor was lit; the roof's shadow fell over the craft and walls); hangar key 75.3 -> 30.9 m, craft contrast 0.394 (check wants 0.38). Level 3: floor centre 0.482, key under the roof. Screenshots: `editor-light-vab-floor.png`, `-side1.png`, `-view.png` before (`o564a`) and after (`o564d`) in the scratchpad.

Known and not from this plan: at level 3 the check "the ground outside must not receive shadows (plan 538)" fails (that room has no ground plane mesh with the marker).
