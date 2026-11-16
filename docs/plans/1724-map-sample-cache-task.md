# Plan 1724 task: measurements and the change

## Measurement setup

- `"C:/Users/mariuse/Repos/godot-build/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.exe" --audio-driver Dummy --path <worktree>/godot -- -harness physics-rate -rate-script launch -rate-map 1 -rate-seconds 60 -install <stock install> -craft "<install>/Ships/VAB/Kerbal X.craft" -saves <temp> -content-settings <temp> -game-settings <temp file with vsync off>`, `PERIAPSIS_FRAME_PROF=1 PERIAPSIS_QUALITY=0`, uncapped, vsync off.
- Baseline is origin/main (6732d798) in a detached worktree; branch is 1724 on top of it. Runs alternate baseline and branch.
- The machine is shared with other agents' editors, so frame times vary between runs. The comparison uses each run's share of the process time, and the `map.sample` mean per frame.

## Runs (`map.sample` = mean per frame over the run's frames)

| run | build | frames | wall ms | process ms | map.sample ms | share of process |
|---|---|---|---|---|---|---|
| base1 | origin/main | 5179 | 10.0 | 3.91 | 1.43 | 37 % |
| br1 | 1724 | 4514 | 12.6 | 4.77 | 0.15 | 3 % |
| base2 | origin/main | 3866 | 14.0 | 5.95 | 2.23 | 37.5 % |
| br2 | 1724 | 6876 | 7.8 | 2.60 | 0.09 | 3.5 % |

Cause (temporary split on the branch, not committed): `ols.build` (the vessel path rebuild in `GetVesselPath`) was 4605 ms over 1080 rebuilds in 6583 frames, 0.70 ms a frame of the 0.76 ms `map.sample`. The rebuild ran about 18 times a second while the craft burned, about 4.3 ms each. `ols.bodies` was 0.02 ms a frame.

## Checks run

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental` on the branch: 0 warnings, 0 errors.
- Targeted Sim tests (orbit line, map, manoeuvre, encounter and contract classes): 242 passed.
- Quick tier of `tests/Periapsis.Sim.Tests` (`Tier!=Install&Tier!=Slow`): 6172 passed, 1 skipped, 0 failed.
- `-harness map -site orbit` on the branch: exit 0, `failures: []`.
- `-harness physics-rate -rate-script launch -rate-map 1` on the branch: passed in both runs.
- Map screenshots (the launch with the map open, baseline and branch): the same path, pills and layout.
