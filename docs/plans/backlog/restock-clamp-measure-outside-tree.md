# Launch clamp measured before its node is in the tree (main's head, with ReStock)

**Found by:** plan 1638 (experimental branch), `-harness launch` with Kerbal X on the 16-mod copy (ReStock loaded). **Code:** main's
`godot/Scripts/LaunchClampNodes.cs` (`MeasureMeshLength`, lines 98 and 102).

Four Godot errors `Condition "!is_inside_tree()" is true` from `GlobalTransform` reads in `MeasureMeshLength`: the clamp's mesh is measured before its
node joins the scene tree, so the global transform is the identity [H: the measured tower length is then wrong for the ReStock clamp model]. Not seen
in the stock run of the same scenario [H: not checked side by side]. Candidate fix: measure in the holder's local frame, or after the node is added.
