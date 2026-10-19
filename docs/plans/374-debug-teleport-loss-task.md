# 374-debug-teleport-loss-task.md - task list

- [x] Reproduce with crew aboard: pod, Kerbal X and Kerbal 1 on the pad, flying, every placement
- [x] Cause: orbit placed inside the atmosphere burns the craft up (real loss, crew returned at once in sandbox)
- [x] Refuse orbit altitudes below the atmosphere top
- [x] Neutral "Debug: moved" message for orbit and land
- [x] Tests: `DebugTeleportLoss374Tests`
- [x] Full `dotnet test` once; sim (net8.0 + netstandard2.1) and godot build
- [x] Guarded squash merge
