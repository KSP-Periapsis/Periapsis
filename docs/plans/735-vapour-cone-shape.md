# 735 - The transonic vapour effect is a cone, not a ball

**Fixes:** known-bugs entry "Flight: the transonic vapour cone looks like a ball, not a cone" (deleted from the list).

## Problem

Plan 646's transonic collars were drawn with a unit `SphereMesh` squashed to an ellipsoid (1.3 radii wide, 1.1 long), so near Mach 1 the effect read as a cloud ball round the craft. The owner wants the original's look: a cone opening backwards round the flow axis, thin-walled and see-through, fading in and out over the Mach 0.9 to 1.1 band. The position (just behind the craft's sharpest diameter step, at the wing root on a plane) is right and unchanged.

## Findings

The install has no mesh or texture for this effect (the original draws it procedurally), so the shape is project-chosen to match the original's look. The band, level and placement rules (`AeroFxRules`, `CraftFlowProfile.Collars`) are untouched.

## Change

`godot/Scripts/MachFxNodes.cs`: the shared mesh is now `BuildBell()`, a thin open-ended bell along +Y (0 narrow front rim at radius 0.2, 1 open mouth at radius 1, radius `0.2 + 0.8 t^0.85`), 40 around by 12 along, UV.y along the flow. `Place` scales it to 1.9 radii wide at the mouth and 3.4 radii long, its narrow rim on the step, axis along the flow. The shader reads `UV.y` as the along-flow coordinate (0 at the rim on the step); the facing term keeps the wall see-through edge-on and denser face-on. No sim change; cost unchanged (same three nodes, one mesh, one material).

## Measured

Harness: `PERIAPSIS_AEROFX_SCENE="9000:300:0:1"`, `PERIAPSIS_MACH_FX_FORCE="1:0:0"`, Kerbal X, `-harness pad-idle -site orbit`, `PERIAPSIS_FX_SHOTS` camera 35 m at 10/100: a cone opening aft from the step round the stack. 1 collar visible. (Before: the ellipsoid, a ball, plan 646's pictures.)
