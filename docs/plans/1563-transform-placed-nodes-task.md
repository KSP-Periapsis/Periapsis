# Task 1563: attachment nodes written as NODE blocks at a model transform

1. `data/Parts/TransformPlacedNodes.cs`: read top-level `NODE` blocks with `transform`; offer them as nodes once resolved.
2. `DynamicNodesData.ResolvePoints`/`PointsFromModel`: resolve these parts from the model with the MODEL scale applied.
3. `AttachmentNode.ParseAll`: append them after the part's own and node-set nodes (a duplicate key keeps the line).
4. Tests in `TransformPlacedNodesTests`; census counts for the reference install and the mods install.
5. Delete the known-bugs entry. Run the quick tier and the targeted tests, build sim and godot (0 new warnings).
