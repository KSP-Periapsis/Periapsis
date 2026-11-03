# 1434-lattice-gap-pick.md — a ray through a gap of a box-picked part lies on its near box face

**Status:** DONE (2026-11-03).
**Branch:** `1434-lattice-gap-pick-b`
**Fixes:** owner report 2026-11-03: surface mounting on the Size 1.5 Decoupler fails exactly where the gaps between its struts are; aiming at a strut works. Follows plans 1280, 1430, 1432.

## Problem and cause
Plans 1280 and 1430 test a box-picked part (decoupler, clamp, open lattice part) against the box round its meshes, but `SurfaceHitUnderCursor` skipped the part the drawn hit was already on (`i == index`). A ray through a gap of the near side of the part's own mesh reaches a strut of the far side: the drawn hit is on the same part, so the box was never consulted and the mount point lay on the far strut, behind the gap. The ghost then appeared inside or behind the part. Then `EvaluateSurface`'s probe cast the same ray against the mesh again and overrode the box point with the far strut's. Plan 1432's harness aimed at the centre, where the ray misses the mesh entirely (the case plan 1430 fixed), so it passed. Measured before the fix (`editor-attach` gap sweep, hand `RCSBlock_v2`): 26 of 103 gap hovers on the decoupler, 26 of 103 on the girder segment, 24 of 107 on the long girder segment and 20 of 104 on the adapter put the point on the far side.

## Solution
- `EditorSurfaceAttach.BoxFaceBeatsDrawnHit(boxDistance, bestDistance, drawnHitIsThisPart)`: against another part's drawn hit the box wins when nearer (as before); against the part's own drawn hit it wins only when nearer by `BoxFaceMarginMetres` (0.1 m, `[H]` our choice: a strut's surface lies centimetres inside the box face, a far-side strut a part's width behind it), so aiming at a near strut still lies on the strut.
- `SurfaceHitUnderCursor` no longer skips the drawn part; `EvaluateSurface`'s same-ray probe ignores a mesh hit farther than the picked point by that margin.

## Tests
`SurfacePickBox1430Tests` (the rule: another part, own part inside and outside the margin). Harness `editor-attach` section 5: a hover sweep through gaps of the decoupler and the five lattice parts (8 camera directions, up to 12 gap points each, with and without a tank behind, hands `solarPanels5`, `GooExperiment`, `RCSBlock_v2`) must name the part and put the point on the near side; the single-click gap cases (radial part clicked through a gap, with and without a tank behind) keep the old ones passing.
