# 672: gear default orientation re-checked; launched parts get their own skinned meshes

**Fixes:** the known-bugs entry "Landing gear default placement orientation is wrong" (removed), and the "Not done" of plan 664 (flight head).

## Gear

The entry asked for the LY-01 to be held wheel down, rolling along the craft's forward axis. Plans 585 (`EditorPlacement.GearLean`: strut leaned toward the floor, up to 45 degrees) and 633/633b (the roll that puts the wheel lower and along the fuselage) already do exactly that. `-harness editor-fixes -gear-only 1` (36 placements, passed) shows the LY-01 on a Mk1 fuselage in the spaceplane hangar, Radial x2, with both wheels below the attach points and in line with the fuselage. Nothing in the gear or mirror code changed.

## Flight skinned-mesh sharing

`VesselNodes.InstancePart` duplicated a template without `SkinNodes.CopyFor` (plan 664), so launched parts of a skinned model (the drills) shared the template's mesh and a skin rewrite on one would show on all. It now calls `SkinNodes.CopyFor(template, copy)` as `EditorPartModels.Instance` does. Not covered by an automated test: the flight head has no scenario that builds a drill vessel; the editor one (`-sym638 drill`) checks the same call.
