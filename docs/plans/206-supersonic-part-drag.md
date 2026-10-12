# 206-supersonic-part-drag.md — Per-part supersonic drag against the reference, and the occlusion coefficient

**Status:** DONE (2026-10-12). Occlusion now lowers a face's coefficient as well as its area. The remaining residual is
the RCS blocks (part substitution question, known-bugs).
**Branch:** `206-supersonic-part-drag`
**Fixes:** known-bugs "Body (cube) drag about 2× the reference above Mach 1". It is replaced by the narrower
"Supersonic body drag: `RCSBlock` ~1.4× the reference". Also closes the "mounted `MK1Fuselage` unchecked" bullet.
**Evidence:** `OBS-2026-10-12-round3-reconstruction` items 3 and 5a (`[P]`).

## Problem

`Aeris 4A` cube drag was 1.7–1.8× the reference above Mach 1, gear up. Per part at Mach 1.1, ours / reference:
`advSasModule` 13,794 / 604 N, `MK1Fuselage` 2,453 / 576, `RCSBlock` 9,866 / 6,863; the rest close. The SAS module and
the fuselage each have an end face almost fully covered (0.07 of 1.28 m², 0.12 of 1.21 m²). We subtracted the covered
area and flew the leftover strip at its full stored coefficient. The reference's 5a reading shows the coefficient falls
too: 1.213 m² at 0.9716 reads 0.118 m² at 0.7081.

## Change

`DragCubeSampler.OccludedFace`: the covered area leaves at coefficient 1, so `A'·c' = A·c − covered`, clamped at zero.
That reproduces 0.7081 to four digits and the fully covered face's 0 / 0. `DominantFace` uses the same rule. Unit test:
`DragCubeSamplerTests.Partial_occlusion_lowers_the_face_coefficient_as_well_as_its_area`.

## Verification (live, `AeroNetAt` + `DragBreakdown`, gear retracted and settled)

| Mach | Cube total before | after | reference |
|---|---|---|---|
| 1.1 | 71.7 kN | 54.0 | 42.3 |
| 1.5 | 108.2 | 80.2 | 65.3 |
| 2.0 | 141.5 | 103.8 | 79.3 |
| 2.5 | 214.3 | 156.0 | 117.5 |

Mounted `MK1Fuselage` (drag, N) at 100 / 160 / 256 m/s, AoA 0 / 7: 336 / 1,012, 696 / 2,128, 1,596 / 5,130 against
306.9 / 944.8, 660.8 / 2,052.9, 1,486.5 / 4,795.6 (+4 to +9 %). What is left above Mach 1 is the four RCS blocks
(~1.4×). Our craft loads `RCSBlock`, the reference `RCSBlock.v2`. Subsonic whole-craft drag falls further below the old
flattened-cube reference; a restored-cube reading is requested (known-bugs).
`dotnet test Periapsis.sln`: Data 754, Sim 2197 passed.
