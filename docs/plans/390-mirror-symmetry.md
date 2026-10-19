# 390-mirror-symmetry.md - Mirror reflects opposite the aim, Radial rotates

Owner bug after 353: in the VAB, Mirror and Radial "act mixed up". The original's definition: **Mirror** puts the copy on the opposite side of wherever you aim: the reflection across the plane through the parent's axis perpendicular to the direction from the axis to the aim (so any aim angle gives a twin exactly 180 degrees round, reflected, forward kept). **Radial** puts N copies rotated evenly about the parent's axis (2x = a 180 degree rotation, same handedness, same side presented).

## Findings

1. **The enum names were the inverse of the file's.** `EditorSymmetryMethod.Mirror` was the ring (rotation) and `.Radial` the left/right twin; the bar's labels were flipped over them (plan 327) so the buttons read right, but `symMethod` in a `.craft` is the enum's name, and the file's `Mirror` is the reflection (docs/01 section 12.6.3: 576 Mirror groups reflect `pos` through the root's plane, 253 Radial rotate). So a saved ring wrote `Mirror`, a loaded original Mirror group came in as the ring, and the copy of a part on one of a loaded pair used the rigid map instead of the reflection. Fix: the enum is swapped by meaning (Mirror = reflected twin, Radial = ring), every reference swapped textually in sim, data-facing code, tests, the harness and the frozen Unity head (so no behaviour changed by the swap itself), `RadialOpposite` renamed `MirrorTwin`. The file now round-trips with the original's names, the bar's labels are the enum's own names, the facility defaults stay by behaviour (SPH Mirror, VAB Radial), the count clamp (Mirror is 1 or 2) and the key cycle (X, R) follow.
2. **The VAB Mirror twin was not opposite the aim.** On a standing parent the "sideways" axis was a fixed fallback (cylinder x Z, i.e. world X), so only X flipped: aiming at 90 degrees put the twin beside the primary instead of across. In the VAB (`draft.Facility == VAB`) the twin now uses `EditorSymmetry.AimOppositeTwin`: girth offset negated, height along the axis kept, frame reflected across the plane perpendicular to the aim (`ReflectedRotation`, forward = the parent's axis, mount axis outward); on the axis, or with no mount axis, it is the half turn about the axis. The SPH keeps the centre plane (cylinder x vertical).

## Before and after (position of the copy of a part aimed at azimuth a, radius 0.5, y = -1, standing tank; unit tests `EditorMirror390Tests`)

| Mode (label before -> after) | Aim | Before | After |
|---|---|---|---|
| Mirror 2x (VAB) | 0 deg | (-0.5, -1, 0) | (-0.5, -1, 0) |
| Mirror 2x (VAB) | 37 / 90 / 150 / 251 deg | X flipped only: (-0.5cos a, -1, 0.5 sin a), beside the aim at 90 | (-0.5cos a, -1, -0.5 sin a), exactly opposite, frame reflected, mount outward, fore/aft kept |
| Mirror 2x (SPH) | any | across the centre plane | unchanged |
| Radial 2x | any | half turn about the axis, same handedness | unchanged |
| Radial 3x, 4x | any | even turns about the axis | unchanged (tested) |
| file `symMethod` | ring / twin | ring wrote `Mirror`, twin `Radial` | ring writes `Radial`, twin `Mirror` (the original's) |
| bar labels, X and R keys | | Radial = ring, Mirror = twin | same words, now the enum's own |

The owner's later remark (Radial "moves both to the same side", only Mirror opposite) agrees with this: Radial copies are the same part turned, never reflected. Another reading is that the button words were swapped; the code's behaviour per word was Radial = ring, Mirror = twin all along, so no word change was made beyond the file names.

## Checks
`EditorMirror390Tests` (aim angles, reflection, Radial half turn and N-fold, defaults, SPH centre plane), the updated `EditorPlacementTests`, plus the editor symmetry/placement/draft/353 tests; `-harness editor-symmetry` passes (counts 2, 3, 4 both methods, four azimuths).
