# Task 1580: overlap stacked clamp girder sections on the lattice grid

1. `sim/Presentation/LaunchClampRule.cs`: `SectionPitch`, `TowerStackCount`, `TowerStackScale`.
2. `godot/Scripts/LaunchClampNodes.cs`: measure the pitch at capture; stack copies at the pitch; use the stack rules.
3. `godot/Scripts/Harness/Flight/PartStateCheck.cs`: report section count, pitch and mesh length per clamp.
4. Tests in `PartPoseRulesTests` (`Plan1580_*`); `-harness pad-idle` against the mods and reference installs.
5. Quick tier, targeted tests, build sim and godot (0 new warnings).
