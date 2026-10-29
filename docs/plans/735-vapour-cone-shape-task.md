# Task 735 - vapour cone shape

Read `docs/plans/735-vapour-cone-shape.md`. Done in one pass by the planning agent (owner treats known-bugs fixes as approved). Only `godot/Scripts/MachFxNodes.cs` changes (bell mesh, placement, shader UV).

Acceptance: `dotnet test Periapsis.sln` two `Passed!` lines; `godot/` builds; the forced-condensation picture from the plan shows a cone opening aft.
