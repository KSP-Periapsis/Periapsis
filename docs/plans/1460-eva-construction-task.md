# 1460 task: EVA construction

Branch `1460-eva-construction`. Quick tier plus targeted tests, 0 new warnings, no plan number in file names (topic: `PartAttach`, `EvaConstruction`).

- [x] Slice 1: `PartAttach` (pure), `World.ReplaceParts`, session attach/detach (merged 8bfcf178).
- [x] Slices 2 and 3: placement from inventory with the gates (engineer, reach, mass limit by gravity, helpers), take off, move (merged 0af70f74).
- [x] Slice 4: crew window button, grid, part-menu actions, harness `science -science-script construction` with screenshots (sun at 70 degrees).
- [x] Updated `inventory/09-eva-construction.md`, `inventory/README.md`, `00-project-plan.md`, `godot/README.md`.

Checks: part count and total mass conserved across place and take; the craft does not slide when its centre of mass moves; save round trip; nothing is created from nothing.
