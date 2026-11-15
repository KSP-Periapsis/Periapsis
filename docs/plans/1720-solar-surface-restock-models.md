# Plan 1720: solar shade rays start on the drawn panel face, whatever model a part points at

**Follows:** plans 1695, 1703, 1707, 1715 and 1718 (the solar shade rays and their sun-catching surface). GitHub issue KSP-Periapsis/Periapsis#9.

**Fixes:** owner report, the mod build with ReStock installed, the same OX-4L 1x6 panels and the "Show solar rays" switch on: the rays of the row nearest the mount started
further inside the craft than the panel's mounting points, inside the tank.

## Problem

ReStock replaces the stock panel's model (`ReStock/Assets/Electrical/restock-solarpanel-1x6`, found through `MODEL`). Its model file's root object carries a translation of
(0.5, 0.328, 0) m. Measured on the modded copy, with the patched config (the `solarPanels4` part after ModuleManager, `ModelOrigin` ReStock): the module keeps
`ModuleDeployableSolarPanel` with `animationName = 1x6SolarPanels`, `secondaryTransformName = panel6`, `breakName = sunParent`, and names no `pivotName` or
`raycastTransformName`, so the tracking pivot is the default `sunPivot`, which the ReStock hierarchy has (under `sunParent/sunBase`).

The drawn panel does not carry that translation. The head places a part's model root by its `MODEL` block alone (`ModelBuilder.Build`: the root's position is not applied;
plan 1588 took the root rotation out), and the walk `PartMeshBounds` that the support points and the shadow blockers use says the same ("the model root's own position is scene
junk and the loader zeroes it"). `SunCatcherSurface` applied the root's position, so every sample of the ReStock panel sat 0.5 m in +X and 0.328 m in +Y from where the panel is
drawn. The row nearest the mount was at x = +0.351 (deployed) where the panel is drawn at x = -0.149, which is inside the tank for a panel mounted on its skin. The stock panel
has no root translation, so the stock tests passed. The blockers were right all along, because they use the drawn walk.

The same resolver also ignored three things the drawn part has: the `MODEL` block's position, rotation and scale (with the part's model scale), the second and later blocks of a
part drawn from several models, and the inactive objects and collision meshes the walk skips. A deploy pose was applied to the root too.

## Design

- **Placement** (`data/Parts/SunCatcherSurface.cs`, `PlacedBlocks`). The part's models are the `PartMeshBounds.BlockSet` when the part has several blocks or a turned one,
  else the first model with the `MODEL` block's position (`PartModelBlockPosition`) and the part's model scale: the same placement the support points use. Each block's
  points go through its placement last (`Start.Apply`: scale, rotation, translation). The first block is the one the deployed poses are read from; the blocks beside it keep
  their stored poses. The sample points and the pivot are in the part frame, the frame the support points are in.
- **Root** (`Apply`). The model root's own position is not applied (as the walk and the head do); its rotation and scale are.
- **Walk** (`GatherBelow`, `AddMesh`). Inactive objects and collision meshes are skipped, as the drawn walk skips them.
- **Shadow blockers are unchanged.** `PartHullPoints` and `PartMeshBounds` already walk the drawn model, so the panel's shape was right; only the sample origins moved.

Measured on the modded copy (`PERIAPSIS_MOD_CORPUS`), the ReStock 1x6 deployed: the nine samples lie within **6.2 mm** of the drawn face (worst), the first row sits
**0.149 m** outside the skin of a `fuelTank` (radius 0.625 m), the rows at 0.774, 1.891 and 3.007 m from the axis, radially outward. Before the fix the first row was at
x = +0.351, inside the tank, and the same check measured the face 47.8 cm away (negative control: the root translation put back, the test fails on that sample). The stock 1x6
deployed: worst 11.7 mm (its samples were already right; this checks the same walk on the stock model).

## Not in this plan

- The panel's own tracking pivot and the deployed clip are read as before (plan 1703); a mod that changes the clip's own transforms is read as the clip says.
- Multi-block parts: the code takes the first block that holds the raycast object. No corpus part with a raycast object in an extra block was checked.
- Other mods' solar panels (ReStock's 3x2 and shrouded panels, other mod panels) are not measured here; the corpus test reads the OX-4L 1x6 only.
- The owner's craft is not known. The harness picture uses `tools/shade/four-1x6-ra2.craft` (see the task doc).

## Outcome

See `docs/plans/1720-solar-surface-restock-models-task.md`.
