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
