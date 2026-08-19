# 015-multipart-vessel.md — Draw every part, not just the root

**Status: SKETCH.** Not a ready-to-implement plan. No task doc. Do not start this
while 014 is open. Written so M2 is split into named pieces instead of one wall.

## Goal

A craft with more than one part looks like that craft. Child parts sit on their
attach nodes relative to the root (and to each other). Staging that drops a part
in `sim/` makes that part disappear or become a second vessel you can see.

## Why this is its own plan

`PartVesselRenderer` draws `PartNames[0]` only. Headless already stages, decouples,
and docks. FreePlay cannot show any of that. The editor (016–017) cannot exist
until a multi-part assembly is a renderable thing. This is a FreePlay / flight
problem first, not an editor-UI problem.

## Likely contains

- Walk the craft document / assembly graph the sim already has (`sim/Craft`,
  `data/Craft`, `data/Parts` attach nodes).
- One GameObject per part, posed from parent node + child node, same Factor + Y↔Z
  as today's root.
- After a stage/decouple, the new debris vessel gets the parts the sim gave it.
- Still no editor, no symmetry gizmo, no part picker.

## Depends on

013 Factor is done. 014 (close-range dirt) is not a hard depend — a multi-part
stack is visible at Factor 1 either way. In practice finish 014 first so the
pad you assemble on is a bench, not a 30 km ramp.

## Open questions (for the real plan)

- Does the sim already expose a per-part world pose, or does Unity have to
  reconstruct it from the craft tree every frame?
- Root-relative vs parent-relative when a part is surface-attached, not stacked.
- What happens to the placeholder cylinder — one per vessel or gone once any
  real part loaded?

## Out of scope here

Editor UI, symmetry, tweakables, `.craft` writing, stock shaders.
