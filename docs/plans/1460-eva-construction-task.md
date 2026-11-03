# 1460 task: EVA construction

Branch `1460-eva-construction`. Quick tier plus targeted tests, 0 new warnings, no plan number in file names (topic: `PartAttach`, `EvaConstruction`).

- [ ] Slice 1: `PartAttach` (pure), `World.ReplaceParts`, session attach/detach, `PartAttachTests` (Sim).
- [ ] Slice 2: placement from inventory with the gates (engineer, reach, mass limit by gravity, helpers), `EvaConstructionTests`.
- [ ] Slice 3: move a part (detach then attach, restoring on refusal).
- [ ] Slice 4: mode toggle, item grid, gizmo reuse, harness scenario `eva-construction` with screenshots (sun high).
- [ ] Update `inventory/09-eva-construction.md`, `inventory/README.md`, `00-project-plan.md`.

Checks: part count and total mass conserved across place and take; the vessel's centre of mass does not move the craft; save round trip; nothing is created from nothing.
