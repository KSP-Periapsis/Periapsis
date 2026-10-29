# 752 task

Split a LiquidFuel resource request into LF and Oxidizer parameters in the 0.9:1.1 ratio (total kept). Tests: generated pairs, LF-only vessel fails, both pass; old single-LF contract still completes (`ContractsSession426Tests`). Build godot with 0 warnings; full `dotnet test Periapsis.sln` shows two Passed! lines.
