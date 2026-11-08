# 1563: attachment nodes written as NODE blocks at a model transform

**Fixes:** known-bugs "\"Undersize Signals Intelligence Satellite\" has no attachment nodes" (entry deleted).

## Problem

Owner 2026-11-07: the DMagic `dmSIGINT.Small` part has no nodes in the editor. Its config has no `node_stack_*` lines;
it writes `NODE { name = top; transform = Node.Stack.Top; size = 2; method = FIXED_JOINT }` blocks, which place the node
at a named object of the model (here through a `MODEL {}` block with `scale = 0.5, 0.5, 0.5`). The part reader only turned
`node_stack_*` / `node_attach` lines into nodes (plus a `ModuleDynamicNodes` part's blocks, plan 753).

## Change

- `data/Parts/TransformPlacedNodes.cs` (new): reads a part's top-level `NODE` blocks that carry `name` and `transform`
  (not for a part with `ModuleDynamicNodes` sets: that is plan 753's case) and offers them as `AttachmentNode`s keyed as
  the config would write them (`top` is `node_stack_top`, `srfAttach` is `node_attach`, via `B9PartSwitch.NodeKeyOf`).
  A key a `node_stack_*` line already gives keeps the line; a block whose model object is not found offers none.
- `DynamicNodesData.ResolvePoints` (the model read of plan 753, called from `PartModelData`) resolves these parts too: the
  position and forward axis of the named object composed from the root's children down, times the model's scale and the
  `MODEL` block's `scale` (same code as the node-set mounts; `PointsFromModel` takes name/transform pairs).
- `AttachmentNode.ParseAll` appends the resolved nodes (metres, like the node-set mounts).

## Census (before/after nodes)

Parts with top-level `NODE` + `transform` blocks and no node sets, nodes offered before and after:

- Reference install: 8 of 516 parts, 24 nodes before, 52 after (EquiTriangle0/1/1p5/2: 3 to 6 each; rotoServo_00/02/03/04: 3 to 7 each).
- KSP-modtest `GameData`: 27 of 1,428 parts, 40 nodes before, 257 after: DMagic OversizeScience (dmSIGINT 0 to 2, dmSIGINT.End 0 to 1,
  dmSIGINT.Small 0 to 2, dmReconSmall 0 to 2, dmReconLarge 0 to 2), 12 Near Future cluster mounts (0..2 before, 11..24 after),
  3 Near Future landing pods (2 to 5/6/6), plus the 8 stock parts above (shipped in that install too).
- `dmSIGINT.Small` after: `node_stack_top` at (0, +2.02, 0) pointing +Y and `node_stack_bottom` at (0, -2.02, 0) pointing -Y, size 2.

## Tests

`TransformPlacedNodesTests` (synthetic model: block read, no points means no nodes, MODEL scale and direction applied, a
config line keeps its key, a missing object offers none); install-backed: the reference install count, and the mods
install (`PERIAPSIS_KSP_MODTEST`) count plus the `dmSIGINT.Small` positions and directions. `DynamicNodes753Tests` unchanged and green.

## Outcome

Quick tier green (Data 1,317, Sim 5,824 + 1 skipped); `DynamicNodes753`, node-set, robotic, attach, symmetry Sim tests 152 green.
