# Plan 585: a rolled landing leg's Radial 2x twin leans a different way

**Status:** done (sim fix and sweep; no in-engine screenshot taken)

## Problem
Owner report 2026-10-24: in the SPH with Radial 2x, a landing leg on the side of a fuselage got a twin that was not its mirror image (one strut out to the side, the other hanging otherwise).

## Diagnosis
`landingLeg1` / `landingLeg1-2` have a mount direction tilted off its dominant axis (`node_attach` dir (0, 0.57, 0.82)), and plan 540's per-part negated axis is X. When the player rolls the leg a quarter turn, X lies along the fuselage and plan 561's guard swapped the negated axis to Y. Negating Y does not reflect a mount direction with a Y component, so the twin's strut and foot lean differently. The 561 sweep only checked the dominant mount axis, cardinal normals, and no player tilt, so it passed.

## Change
- `EditorSymmetry.ReflectedRotation` (forced-axis branch): when the mount direction has a secondary component above 0.05 and none along the negated axis, that axis stays negated (it is the axis the part is symmetric about), even when a roll puts it along the fuselage.
- `EditorMirrorImage561Tests`: the sweep adds belly, diagonal and off-cardinal normals and three player tilts (identity, 25 degrees about X, 40 degrees about Z), and checks the exact (not only dominant-axis) reflection of the mount direction. The original checks run on the original cases.

## Follow-up (owner: the part was the LY-01 `GearFixed`, not a leg)
`GearFixed` has `mirrorRefAxis = 0,0,1` and node direction (0.011, 1, 0); the 0.011 is below the first fix's 0.05 threshold, so when its Z lay along the fuselage plan 561's guard still swapped the negated axis to X (the gear's travel axis), turning the twin end for end. The threshold is now 0.005 and the negated axis must have under half the secondary component. The sweep's exact-mount check uses it (tolerance 0.03 for a stock rounding of 0.01). Before: GearFixed failed 56 sweep cases; after: 0. Not done: the live-editor harness comparison and screenshots, and the owner's "wheels down by default" gear orientation (needs the wheel axis of the model and a tilt, not only a roll).

## Live-editor check (`-harness editor-fixes -gear-only 1`, `EditorCheck.Fixes.cs` `AddGearMirror`)
GearFixed placed through hover, Q/E roll and tilt presses and a click on a Mk1 fuselage at three heights x 3 rolls x tilts (36 cases), Radial x2: the draft negates the part's Z in every case, and the drawn holders' axes are exactly the reflection across the vertical plane through the fuselage with one axis negated (checked on the drawn transforms; same result before the 0.005 fix, so that fix did not change these placements). Radial is therefore a true mirror here (screenshots `editor-gear-*_lean.png`). The Mirror button (opposite side, plan 560) gives the owner's picture: the twin on the diametrically opposite point of the hull (a belly gear gets a twin on the upper side pointing up), which is that button's design, not a pose bug: `-gear-method 1` reproduces it (`editor-gear-GearFixed-az-50-roll0-tx0-tz0_mirrorbtn.png`).

## Gear default lean (owner choice)
`EditorPlacement.GearLean`: a part named gear or leg held on a hull in the spaceplane hangar starts leaned toward the floor, its strut (along the surface normal) turned about the horizontal axis across it by min(45 degrees, angle to straight down); a side gear points 45 degrees below horizontal, a belly gear straight down, keys work from there; the twin is the reflection so it leans the same. Harness check: strut elevations 45 and 90 below horizontal on side and belly mounts.

## Outcome
Without the fix the extended sweep fails 156 of 247,680 cases (landingLeg1 x60, landingLeg1-2 x96, e.g. SPH Mirror, belly-side normal, roll 180/270); with it 0 of 247,680 fail. In-engine screenshot not taken (no editor harness scenario places a rolled leg; the sweep is the check).
