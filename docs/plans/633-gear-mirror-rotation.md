# Plan 633: a gear's twin rolls the mirror image of the primary; LY-01 rolls along the craft; a loose assembly is picked up whole

**Status:** done (owner pre-approved the plan stage)

## Problem
Owner reports 2026-10-24: (1) with Radial 2x and with Mirror the landing gear "still points in different directions" when the player rotates it ("wings work, but probably only because I do not need to rotate them"); (2) the LY-01 "wheels point down now, but they align sideways"; (3) picking up a composite ghost part picks up from the clicked part down, not the whole stack.

## Owner decisions (answering plan 585's open question)
- The counterpart is the mirror image across the vertical plane through the craft axis: position, attach normal and the player's applied rotation. Wings stay as they are.
- Clicking any part of a loose (unattached) assembly takes the whole loose assembly.

## Diagnosis
1. The twin is the primary's frame reflected with one local axis negated (plan 540, the original's per-part choice; a reflection is not a rotation). For the LY-01 that axis is Z (`mirrorRefAxis`), which is the wheel's rolling axis (the drawn wheel nodes of all five stock gears spin about the part's X: the axle is X, the rolling axis Z, the strut Y; read off the models by `-harness editor-fixes -sym633 sph`). Negating the rolling axis turns the twin's wheel end for end, and plan 561's guard swapped the negated axis again when a roll put it along the fuselage. Either way the twin's wheel did not roll the way the primary's does once the player had turned the part.
2. The LY-01's node direction is (0.011, 1, 0) (config `1.0, 90.0, 0.0`). `EditorSurfaceAttach.GhostPose` projects the part's Y off the node direction to get a reference for the heading; with a node that close to Y the projection is numerical dust (it pointed along -X), above the 1e-6 fallback threshold, so X lay along the fuselage: the axle along the craft, the wheel rolling sideways. Plan 585's lean turned the strut down but not about the axle. The other four gears have an exact (0, 1, 0) node and fell back to Z, which is right. The fault dates from plan 274's `GhostPose`.
3. `PickOff` took the subtree of the clicked part only.

## Change
- `EditorSurfaceAttach.GhostPose`: a node direction within about 3 degrees of the part's Y uses the Z fallback (threshold 2.5e-3 on the squared projection).
- `EditorPlacement.MirrorNegatedAxis`: a landing gear (a `ModuleWheelBase` of type FREE that is not a rover wheel) returns its axle X as a pinned code (`EditorSymmetry.Pin`); `ReflectedRotation` never swaps a pinned axis, so the twin's rolling axis and mount axis are the exact mirror images of the primary's at any rotation and the axle (symmetric) is the negated one. `StockMirrorNegatedAxis` keeps the original's rule for the stock-pair fit test. Owner design choice that improves on the original (the stock craft files negate Z for the LY-01).
- `EditorPlacementController.PickOff`: a click on a part that is not connected to the root climbs to the top of its loose assembly and takes it whole.

## Checks
- `EditorGearMirror633Tests`: five stock gears x VAB/SPH x Radial/Mirror x six normals x five rolls x four tilts: the twin's rolling axis and mount axis are the reflection across the plane through the craft axis (dot above 0.999), and the default placement rolls along the parent's axis.
- `-harness editor-fixes -sym633 sph|vab` (48 cases each: three gears x Radial/Mirror x four rotation sets x two azimuths, through hover, Q/E and tilt presses and a click): the drawn wheels roll along the part's Z, the twin's rolling and mount axes are the mirror image (dot above 0.999), both wheels roll the same way along the craft, a Mirror twin is opposite across the craft axis, and the LY-01 with no key pressed rolls along the craft axis. `-sym633 stack`: a click on the middle tank of a loose three-tank assembly takes all three (4 entries become 1; cancel restores 4). `-sym633 shot`: `editor-633-mirrored-rotated-gear.png`.

## Outcome
All of the above pass (the sweeps 48 of 48 per building, stack 3 of 3). The existing 540/561/353/595 sweeps pass unchanged apart from the gear's axle being exempt from the 561 "axis along the fuselage keeps its sign" rule (a wheel's axle is symmetric). Not changed: the sim's wheel code (the sim rolls wheels toward the vessel's nose whatever the model's axle, plans 632 and later).

**Superseded for Radial by plan 638** (owner, 2026-10-24): a rotated copy can never be a mirror image of an asymmetric model, so the 633b allowance (0.15 m, "the model, not the placement") was wrong. The Radial twin is a true reflection, drawn flipped; see `638-radial-flipped-copy.md`. Mirror keeps the turned copy and the plan 633b rules below.

## Plan 633b (owner reopened: the screenshot showed the gear upside down and the struts leaning the same way)
My 633 check measured the part's own axes (dot of about 1.0000 against a reflected axis), not the drawn result, and the axle reading was wrong. Measured on the drawn models: the LY-01's wheel hangs off to its X side (offset (-0.8, -0.7, 0) in the part's axes), so the model's plane of symmetry is Z, as the original's `mirrorRefAxis` says; negating X (633) mirrored the wheel to the wrong side. Three fixes:
- `MirrorNegatedAxis` of a gear is the original's axis (Z for the LY-01, X for the others), still pinned against plan 561's swap, so the twin is the exact mirror image at any rotation.
- In the spaceplane hangar Mirror 2x is the same vertical-plane reflection as Radial 2x (owner decision of 633; plan 560's opposite side put a belly gear's twin on the upper side, wheels up). The assembly building keeps the opposite-side rule.
- A gear whose wheel hangs off to one side starts on the one of two rolls (0 or 180 degrees about the normal, which keep its wheel along the fuselage) that puts the wheel lower (`EditorPlacementController.Hover`, by the drawn mesh centre), so the wheels hang below their attach points, not level with them.
Harness check (`-sym633 sph|vab`, 48 cases each, now on the DRAWN wheel meshes in world space): the two wheel centres and the two strut vectors (root to wheel) are reflections across the vertical plane through the craft axis, at the same height, and with no key pressed both wheels hang below their attach points (SPH). Tolerance 0.15 m: the LY-01's wheel sits 0.06 m off its plane of symmetry, so its twin's differs by 0.12 m along the craft (the model, not the placement). Results: 0 failures in both buildings. Unit tests (`EditorGearMirror633Tests`) now check a point off the model's plane of symmetry; the plan 560/390 tests that pinned Mirror as the opposite side in the spaceplane hangar are updated to the plane reflection (the assembly building's Mirror is unchanged). Screenshot, looking along the craft axis from behind: `editor-633-mirrored-rotated-gear.png` (both LY-01 hang down and out, mirror images).
