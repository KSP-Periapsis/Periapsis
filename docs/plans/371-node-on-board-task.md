# 371-node-on-board-task.md - task list

- [x] Reproduce: node removed after a save returns on boarding; node added without a save is lost on EVA
- [x] Cause: `SwitchControlTo` does not write the plan to the record; only `PrepareWorldForSave` did
- [x] `CommitManoeuvrePlanToWorld`, called from `PrepareWorldForSave` and `SwitchControlTo`
- [x] Tests: `ManoeuvreNodeOwnership371Tests` (5), including out of propellant
- [x] Targeted tests (Eva, manoeuvre, burn, resume); full `dotnet test` once
- [x] Guarded squash merge
