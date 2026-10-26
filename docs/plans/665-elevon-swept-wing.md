# 665: elevon on the stock "Swept Wings" trailing edge

**Fixes:** known-bugs entry "Editor: attaching an elevon to a swept wing is horrible" (removed).

## Problem
Only the part `sweptWing` (title "Swept Wings", grey edges) misbehaved: an elevon surface-attached to its trailing edge stood off it.

## Diagnosis (measured, `-harness editor-fixes -elevon665 sweptWing`)
The wing's trailing bevel is shallow: hit normal . thin axis = 0.85 (32 degrees from the face). `EditorSurfaceAttach.FlattenEdgeNormal`
treated anything above `EdgeFaceDot` = 0.8 (37 degrees) as a face, so the slanted bevel normal was kept and the elevon tilted
(thin axes dot 0.524 with the wing). The structural wing's bevel is 45 degrees, hence it worked. Face grid on the swept wing: 0.98 to 1.0 on flat faces, 0.74 to 0.96 on the bevels.

## Change
`EdgeFaceDot` 0.8 to 0.97 (14 degrees), in-plane guard 0.09 to 0.04 (`sim/Craft/EditorSurfaceAttach.cs`, constants only; snap code untouched).
Mirroring code untouched.

## Outcome
Swept wing: hit normal (0.449, -0.894, 0) in the plane, elevon thin axes dot 1.000, 0 m off the plane, 1.27 m aft of the wing centre.
Structural wing: dot 1.000, passes. Picture `editor-665-sweptWing-top.png` looked at: elevon lies flat behind the edge.
