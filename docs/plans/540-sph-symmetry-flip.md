# 540-sph-symmetry-flip.md - a mirrored landing gear in the hangar leans the wrong way

Owner report 2026-10-23: in the hangar, an LY-01 fixed gear on a Mk1 liquid fuel fuselage: with 2x radial the other gear is upside down; with mirror both lean the same way, one through the fuselage. Not a regression of the 525-539 merges (the owner tested the build before them): an old fault.

## Diagnosis

A mirror copy in the original is the reflection of the primary's frame with one of the part's own axes negated (a reflection is not a rotation). We chose the negated axis by geometry (`EditorSymmetry.ReflectedRotation`: the axis that is neither the mount axis nor the fore/aft one, with a "stands on the ground" exception by part name). For a gear on the fuselage side that picked X; the original's pick is Z (the part's `mirrorRefAxis = 0,0,1`), so our twin was the right gear turned a quarter turn about its strut, leaning along the primary's direction.

Measured on the stock craft: of 786 Mirror pairs in the install's craft files (both buildings), every one fits "reflect, negate local X or Z" (never Y) up to nothing else; the axis is a property of the part. Rule `EditorPlacement.MirrorNegatedAxis` [P]: `mirrorRefAxis` if the config has it; else Z when the surface node points along X (fins, wings, control surfaces, wheels, fuel cells), else X (gear bays, RCS, fuselages, engines, panels, node with no direction). 773 of 786 pairs fit; the misses are parts the corpus itself splits (mini fuselage 5 to 8).

Radial 2x is the primary turned half a turn about the fuselage's axis in the original too (`01` section 12.6.3.4: k x 360/N about the parent's axis), so a side gear in the hangar's radial 2x comes out upside down there as well; that is the tool's meaning, not a fault. The owner's second complaint (mirror) is the fault fixed here; the hangar's default tool is mirror.

## Change

`MirrorNegatedAxis(part)`; threaded as an optional `negatedAxis` through `EditorSymmetryCopies.Collect/CommitPose`, `EditorSymmetry.ImagesAbout/MirrorTwin/AimOppositeTwin/ReflectAcrossPair/ReflectedRotation`, the commit in `EditorPlacement` and the Godot controller's ghost preview. With it the twin's rotation is the plain reflection with that axis negated; the old geometric choice remains for callers that pass none.

## Tests / Outcome

`EditorSphSymmetry540Tests`: a sweep of both buildings x radial 2/3/4 and mirror 2 x 11 parts (gear LY-01 and LY-10, rover wheel, control surface, fin, wing, RCS block, radial decoupler, ladder, solar panel, radial engine) x side / top / 45 degrees, 264 cases, plus the stock-pair fit (773 of 786).

| Before the fix (no per-part axis) | Cases failing | After |
|---|---|---|
| Hangar mirror 2x, GearFixed side | X axis negated instead of Z: twin leans the same way | 0 |
| Hangar mirror 2x, GearSmall side | wrong negated axis | 0 |
| Hangar mirror 2x, roverWheel1 side and 45 degrees | wrong axis, wheel turned over | 0 |
| Radial 2/3/4 both buildings, assembly-building mirror, all other parts | 0 | 0 |

4 of 264 failed before, 0 after; 384 editor tests green.
