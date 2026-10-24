# Plan 585: a rolled landing leg's Radial 2x twin leans a different way

**Status:** done (sim fix and sweep; no in-engine screenshot taken)

## Problem
Owner report 2026-10-24: in the SPH with Radial 2x, a landing leg on the side of a fuselage got a twin that was not its mirror image (one strut out to the side, the other hanging otherwise).

## Diagnosis
`landingLeg1` / `landingLeg1-2` have a mount direction tilted off its dominant axis (`node_attach` dir (0, 0.57, 0.82)), and plan 540's per-part negated axis is X. When the player rolls the leg a quarter turn, X lies along the fuselage and plan 561's guard swapped the negated axis to Y. Negating Y does not reflect a mount direction with a Y component, so the twin's strut and foot lean differently. The 561 sweep only checked the dominant mount axis, cardinal normals, and no player tilt, so it passed.

## Change
- `EditorSymmetry.ReflectedRotation` (forced-axis branch): when the mount direction has a secondary component above 0.05 and none along the negated axis, that axis stays negated (it is the axis the part is symmetric about), even when a roll puts it along the fuselage.
- `EditorMirrorImage561Tests`: the sweep adds belly, diagonal and off-cardinal normals and three player tilts (identity, 25 degrees about X, 40 degrees about Z), and checks the exact (not only dominant-axis) reflection of the mount direction. The original checks run on the original cases.

## Outcome
Without the fix the extended sweep fails 156 of 247,680 cases (landingLeg1 x60, landingLeg1-2 x96, e.g. SPH Mirror, belly-side normal, roll 180/270); with it 0 of 247,680 fail. In-engine screenshot not taken (no editor harness scenario places a rolled leg; the sweep is the check).
