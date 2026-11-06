# Plan 1510: Mirror 2x on a part of a mirror pair puts the copy on the opposite side (VAB)

**Branch:** `1510-nested-mirror`. Task doc: `1510-nested-mirror-task.md`. Owner approved.

## Problem
Owner recipe, assembly building: a tank (root); two radial decouplers with Mirror 2x; a tank on a decoupler with Mirror 2x (one tank each side); then two thermometers with Mirror 2x on one side tank. There was one thermometer on each side tank, but BOTH faced the viewer (the near side of their tanks). Expected: the copy on the other tank stands on the opposite side (front of one tank, back of the other).

## Cause
`EditorSymmetryCopies.CarryToSibling` carries a part placed on one of a symmetric pair onto the other member. For a surface mount on a pair it reflected the part across the plane BETWEEN the two parents (`EditorSymmetry.ReflectAcrossPair`, plan 353, made for wings in the hangar). In the VAB the pair's plane contains the view axis, so a thermometer on the front of tank A was reflected to the front of tank B. But the rule Mirror 2x follows in the VAB (plan 560/390: `OppositeTwin`) is the opposite side of the vessel's vertical axis, which is how the pair itself was made, so a part on a pair must follow the same rule about the pair's axis.

## Behaviour (the original game's)
In the original, a part placed with symmetry on a part that is one of a symmetric set is carried onto the set's counterparts through the transform the set was made with, so it ends up on the counterpart where it stands on the primary, seen from the vessel's axis: with a half-turn pair of tanks the front thermometer's copy is on the other tank's back. This is the original's behaviour (owner correction), not a design choice of ours. The original sometimes struggles with symmetry on symmetric parts; our rule must hold at every depth (a pair on a pair on a pair), so the carry uses only the two parents' midpoint and the vertical, never a stored history.

## Change
`CarryToSibling`: in the VAB, a surface mount on a member of a two-member Mirror group is carried by `EditorSymmetry.OppositeTwin` about the vertical axis through the midpoint of the two parents (`OppositeAboutPair`; parents at one height and apart, the part off the axis, else the old rule). Mirror in the hangar (vertical plane, plan 633b), Radial 2x (plane reflection with a flip, plans 638/653) and stack mounts (rigid map) are unchanged. Hover and commit both go through `CarryToSibling`.

## Checks
- `NestedMirror1510Tests`: the exact recipe in an `EditorAssemblyDraft` (VAB): the pair on the primary tank and on the far tank (one on each tank, front and back, positions the point reflection about the axis to 1e-9 m, the mount axis the reflection across the aim plane); three deep (a pair on a pair on a pair); Radial 2x on the primary and on the far tank (strict plane reflection with the flip).
- `-harness editor-fixes -reflection nested|nestedshot`: the recipe through real hover and click on the near and the far tank; draft and drawn holder checked, pictures `editor-1510-nested-<near|far>-<front|back>.png`.
- Regression: all symmetry, mirror, radial, twin, reflection and flip test classes (Data 19, Sim 317 in the filtered run incl. install tier; quick tier Data 1297, Sim 5702), `-reflection sph|vab|shot|wing|nudge`, `-geartwin sph|vab|stack|reattach`, `-elevon structuralWing`, `-shroud blocks`: all pass.
