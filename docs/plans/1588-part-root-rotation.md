# 1588: a part model's own root rotation is not part of the part's frame

**Fixes:** owner report 2026-11-08 ("FL-C1000 Fuel Tank" says stock, its attachment nodes are "all whacky", it looks like side boosters).

## Findings

- **Origin.** `Size1p5_Tank_05` (title `#autoLOC_8310108` = FL-C1000 Fuel Tank) is a Making History part (`SquadExpansion/MakingHistory/Parts/FuelTank/Size1p5_Tank_05.cfg`), in the reference install and in the mods copy.
  In the mods copy ReStock's `PatchesMH/FuelTank/restock-fueltanks-1875.cfg` replaces its mesh with `ReStock/Assets/FuelTank/restock-fueltank-1875-soyuz-1` (a booster-style tank; the stock
  one is a cone-nosed side booster too). "Stock" was right for the config and wrong for what is drawn.
- **Nodes.** Plan 1563 is not the cause (the part has no `NODE` blocks; its nodes are the config's `node_stack_bottom` at y -3.75 and a surface `node_attach`). The stock model's mesh runs y -3.78 to 3.77. ReStock's
  model has its root object turned 90 degrees about Z; the reader applied it, the tank lay along X and its mesh bottom was nowhere near the node.
- **Rule.** A part model's root rotation is not applied (the MODEL block's `rotation` line places the model). Evidence, mods copy and reference install: of the parts whose root is turned and
  whose single surface node says which side the body lies on, the body is on the node's side without the root turn for 16 of 16 and with it for 9 of 16 (identity-root parts: 85 of 91 stock,
  232 of 241 mods copy, the noise floor). `largeAdapter2` (root turned 180 degrees about X): the size-2 top node is under the wide end only without the turn.

## Change

- `ModelExtract.WithoutRootRotation()`; applied in `ModelExtractCache` (every reader of it is a part reader: bounds, hull, drag cube, ladders, RCS, docking, robotics, control-surface hinges) and in the head's
  part extracts (`EditorPartModels`, `VesselNodes`, `ModelBuilder.AddExtraBlocks`). Internal spaces and the navball keep their root.
- `PartDefinition.ModelOrigin`: for a stock-folder part whose first `MODEL` block names a model in a mod's folder; the part card reads "Stock, art by <mod>" (`#PERI_pi_origin_restyled`, 7 languages).
  The part's `Origin` (its config's folder) and the mod census are unchanged.

## Census

Root turned (not identity) before the fix: reference install 8 of 516 parts (7 about Y, `strutCubicOcto` about X); mods copy 85 of 1,405 part models (66 about Y, 19 other: ReStock's soyuz tank,
the adapter, the cupola and pods, SCANsat instruments, Near Future capacitors...). Attachment nodes: none changed (they come from the config); what moved is the drawn mesh, bounds, hull and drag cube of those parts.

## Tests

`PartModelRootRotationTests` (synthetic bar; reference install and mods copy: the tank's bottom node at the mesh bottom to 0.1 m, the adapter's wide end at its wide node, the card text).
Picture: `editor-part-Size1p5_Tank_05-b.png` before (lying along X) and after (upright), `-mods-shots Size1p5_Tank_05 -mods-az 90,270`.

## Not done

The root scale is still applied (1 in every model checked here). Yaw-only root turns of stock-folder `mesh =` parts in the reference install (7) are now ignored too: the one with a discriminating surface node (`omsEngine`) fits without it.
