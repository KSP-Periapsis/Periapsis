# Task 1568: a modded launch clamp's girder reaches the ground

1. `data/Parts/LaunchClampData.cs`: read `trf_towerGirder_name` into `LaunchClampEntry.TowerGirderName`.
2. `godot/Scripts/LaunchClampNodes.cs`: stretch the named girder node (hide the stretch dummy); measure the mesh reach and use it for scale, section count and spacing.
3. Test in `LaunchClampLimitsTests`; `-harness pad-idle` against the mods install and the reference install.
4. Run the quick tier and the targeted tests, build sim and godot (0 new warnings).
