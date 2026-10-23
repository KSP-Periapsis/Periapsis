# 564 - The level-2 assembly building is not shadowed by its own roof

**Problem (owner, 2026-10-23).** "Level 2 VAB does not seem to have any lighting in the middle, it is a big square of shadow there."

**Diagnosis.** The oblique key light (plan 383), the one that casts at the Low level, stands at least twice the build volume's reach from the centre at 35 degrees up. At level 2 that put it at 111 m, with the room's roof top at 85.9 m (level 3: 88 m under a 90.5 m roof; level 1 and the hangar likewise too high or close). Above the roof, the roof mesh shadowed the whole interior from it: `shadowPixelFraction` of the side view 0.23 and a dark floor. The authored ceiling lamps are small-range spots, so nothing else lit the middle.

**Fix.** `EditorInterior.Finish` brings the oblique key down along its line to the build centre until it is `RoofClearance` (2 m) under `RoomTop()` (the highest room mesh bound). The bearing and aim are unchanged.

**Follow-up (same day).** (1) The first fix clamped with the highest room mesh, which also moved level 1's and the hangar's keys (their roofs do not shadow from above: contrast fell 0.52 to 0.28). It now asks the shell collider what is above the build centre (`KeepObliqueUnderRoof`, 20 frames after the room is ready) and applies only to the assembly building from level 2. (2) The level-3 "ground outside must not receive shadows" failure: from level 3 the outside ground meshes are named `model_vab_exterior_ground_v46n` / `model_sph_exterior_ground_v46n`, not `...groundPlane`, so `IsExteriorGround` missed them; it matches `exterior_ground` too. (3) The harness takes the player's orbit camera on the build spot without panels (`editor-light-<vab|sph>-build0.png`, `-build1.png`, yaw 40 and 220, pitch 12) beside the old `-view.png`, which is the panelled default view and is dominated by a wall.

**Craft brightness (owner, 2026-10-23).** The craft looked darker after the lowering. `editor-light` now reports `buildCraftLuma0/1`, the mean luminance of the craft's own pixels (the room hidden for the mask) in the two build-spot shots. Level 2, assembly building: before the fix 0.2855 / 0.2906; lowered key with the unchanged cone 0.2666 / 0.2829; lowered key with its cone widened by the distance ratio (`SpotAngle` to atan(tan(angle) / scale), max 80) 0.2883 / 0.2913, which is the final state. The nearer key's cone had been cutting the build volume's edge.

**Harness.** `editor-light` reports `anchorY`, `roomTopY`, the key lights' positions and `floorCentreLuma` (mean luminance of the floor's centre in the top-down floor view) and fails when the oblique key is not under the roof.

## Outcome

`-harness editor-light` at normal quality, level 2 (`PERIAPSIS_EDITOR_TIER=2`), assembly building: oblique key 111.4 m -> 83.9 m (roof 85.9 m); shadowed share of the side view 0.231 -> 0.060; floor centre luminance 0.358 (unchanged, the floor was lit; the roof's shadow fell over the craft and walls); hangar key 75.3 -> 30.9 m, craft contrast 0.394 (check wants 0.38). Level 3: floor centre 0.482, key under the roof. Screenshots: `editor-light-vab-floor.png`, `-side1.png`, `-view.png` before (`o564a`) and after (`o564d`) in the scratchpad.

After the follow-up `editor-light` passes at levels 1, 2 and 3 (no failures). Level 2 assembly building: oblique key 111.4 -> 82.8 m under the 84.8 m roof, shadow share of the side view 0.23 -> 0.058; hangar and level 1 unchanged.
