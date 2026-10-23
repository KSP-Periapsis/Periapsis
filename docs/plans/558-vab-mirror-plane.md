# 558-vab-mirror-plane.md - Mirror reflects across a fixed plane through the vessel's axis

Owner report 2026-10-23 after 540: Mirror and Radial 2x "do exactly the same" in the VAB; Mirror must be a plane through the rocket, so moving a part forward moves its twin forward too. Same rule in the SPH, where the plane is the vertical one along the nose-tail axis (left/right, like wings).

## Diagnosis

Plan 390 made the VAB's Mirror `AimOppositeTwin`: girth offset negated, i.e. the position of a half turn about the axis, which is what Radial 2x is. The SPH path already flipped only the lateral component; the buttons map to their own enum values in both buildings (`SymmetryBar`, `ToggleMethod`, default by facility), nothing is swapped.

## Change

`EditorSymmetry.MirrorTwin`: the VAB (`aimOpposite` flag, now meaning "vertical axis") takes the hangar's vertical as the axis and the plane with normal vertical x Z (X); the SPH keeps the parent's own axis, plane normal axis x vertical. Position: only the component across the plane flips. Rotation: reflected frame with 540's per-part negated axis. `AimOppositeTwin` is no longer used.

## Outcome

`EditorMirror390Tests` (VAB: twin at (-x, y, z) at five azimuths, forward and up moves carry to the twin, Radial 2x sends forward the other way; SPH: Mirror keeps axis and up moves, flips lateral; Radial keeps axis, flips up), `EditorSphSymmetry540Tests` sweep now checks the fixed plane in both buildings. Editor tests: 385 green.
