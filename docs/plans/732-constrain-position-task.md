# Task 732 - FXModuleConstrainPosition

Read `docs/plans/732-constrain-position.md`. Done in one pass by the planning agent (owner treats known-bugs fixes as approved). Blocks: (1) data parser and its test, (2) `PartPoseNodes` capture and `ApplyConstraints`, (3) call in `VesselNodes.PosePart`, (4) forced-deflection reading in `GimbalSenseCheck`, (5) delete the known-bugs entry, update `docs/00-project-plan.md`.

Acceptance: `dotnet test Periapsis.sln` two `Passed!` lines; `sim/` builds for net8.0 and netstandard2.1, `godot/` builds; `-harness gimbal-sense -craft <a craft with the J-404>` reports `forcedConstraints` all `ok`.
