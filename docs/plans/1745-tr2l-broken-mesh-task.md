# 1745 task: a wheel shows its intact model or its broken one, not both

Plan: `1745-tr2l-broken-mesh.md`. Branch `1745-tr2l-broken-mesh`. Worktree `C:/tmp/p1745-tr2l`.

## Steps

- [x] Read how the flight head picks the wheel objects (`PartPoseNodes.Capture` hides `damagedTransformName`; `ApplyBroken` swaps on break).
- [x] Read the install's `roverWheelTR-2L.cfg` and the model tree of `model.mu` (`WheelDamageModelTests`, a throwaway dump removed before commit).
- [x] Found the editor path (`EditorPartModels.Instance`) never hides the broken object.
- [x] Census of every stock wheel part (14 with `ModuleWheelBase`, 5 with a broken object; all five pairs found with mesh, not nested, broken object active in the file).
- [x] Fix: `PartVisibility.HideBrokenWheelObject`, called from `EditorPartModels.Instance`.
- [x] Tests: `WheelDamageModelTests` (2 install facts: the census of pairs, and the TR-2L names).
- [x] `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- [ ] Harness screenshot of a TR-2L (editor and pad): not taken. See below.

## Checks

- `dotnet test tests/Periapsis.Data.Tests --filter "WheelDamageModelTests|WheelPartDataTests"`: 20 passed.
- The quick tier and the Sim build are run before the commit (see the report).

## Not verified

- **The harness picture.** The Godot head needs a double-precision editor binary (`GODOT_BIN`). The agent's allowed paths hold no built editor (the
  engine build folder is outside the repo and the repo's rules forbid listing it), so no `-harness` run was made. The change is a one-line hide on the
  editor path; the flight path was not changed. Owner to run: `-harness editor-perf` or an editor screenshot with a TR-2L placed, expect only the
  round wheel (`obj_wheel`) and no `wheelBroken`; and a flight with the TR-2L broken, expect the broken wheel only.
- **Pad path.** Read, not run: `PartPoseNodes.Capture` already hides `bustedwheel` for an intact wheel. If the owner still sees both on the pad, the
  cause is elsewhere and this plan is not closed.
- No mod wheel was checked; the census reads the stock install only.
