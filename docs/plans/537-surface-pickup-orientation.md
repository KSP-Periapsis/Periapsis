# Plan 537: a part picked off a sloped surface mount kept the tilt

**Source:** owner report 2026-10-23 (editor): moving a part from a surface mount with angle, it should not keep its angle.

## Diagnosis

`PickOff` handed the picked entry's placed rotation to the hand as its base rotation. For a surface-mounted part that rotation is the hull normal's tilt, so the part was held tilted and a stack snap or free drop kept it. A new surface mount already ignores the base rotation (`EditorSurfaceAttach.GhostPose` aligns to the new hit normal), so only the held/free/stack pose was wrong.

## Change

1. `EditorPlacement.PickupBaseRotation(entry)`: identity (upright, as from the catalogue) for an entry whose child node is a surface node; a stack-attached entry keeps its rotation.
2. `EditorPlacementController.PickOff` uses it for the duplicate and the normal pick-up (the root pick keeps the whole-craft rotation).
3. Test `Plan537_...` in `SurfaceAttach528Tests`.

## Outcome

- Targeted test passes. Not run in the harness (no visual check).
