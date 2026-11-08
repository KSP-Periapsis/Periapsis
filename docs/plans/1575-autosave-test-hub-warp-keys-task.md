# Task 1575: a flaky autosave test, and the warp keys in the space centre

Done in one branch; see `1575-autosave-test-hub-warp-keys.md` for the diagnosis (no regression, a clock race in the test) and the change (`WarpKeyEdges`, `PollHubWarpKeys`, the test helper).

Acceptance: `WarpKeyEdgesTests` and `AutosaveRotationTests` pass; `-harness hub` writes `warpKeyFaster` (rate 10) and `warpKeyReset` (rate 1) and passes; `dotnet build godot/Periapsis.Godot.csproj` has 0 warnings.
