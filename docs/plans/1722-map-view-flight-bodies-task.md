# Plan 1722 task: measurements and the change

## Measurement setup

- Harness: `"<godot editor double console>" --audio-driver Dummy --path <worktree>/godot -- -harness physics-rate -rate-script launch -rate-map 1 -rate-seconds 60 -install <install> -craft "<install>/Ships/VAB/Kerbal X.craft" -saves <temp> -content-settings <temp> -game-settings <temp file with vsync off>`, `PERIAPSIS_FRAME_PROF=1 PERIAPSIS_QUALITY=0`, no `--max-fps` (uncapped, vsync off).
- `-rate-map 1` (added on the launch script by this plan) opens the map at setup. The craft goes straight up at full throttle and reaches about 15 km, with the predicted path at Ap 27.9 km and Pe -598.7 km (a suborbital path that meets the ground).
- Installs: the stock install, and the mod set (a plain copy with the stock `PartDatabase.cfg`, so the parts are the same).
- Machine: other agents' Godot editors ran alongside (each about 6.8 GB, 230 to 310 s of CPU), so frame times swing 2 to 3 times between identical runs. The comparison below uses each run's own scope shares of the process time.

## Runs (process = `processFrameMeanMs`, wall = `wallFrameMeanMs`)

| run | build | install | frames | wall ms | process ms | pose-nodes ms (share of process) | pn.bodies ms | map.sample ms |
|---|---|---|---|---|---|---|---|---|
| A1 | exp (experimental-native-modssupport) | mod set | 2296 | 24.2 | 12.3 | 7.98 (65 %) | 1.85 | 3.80 |
| A2 | exp | mod set | 4550 | 12.3 | 5.1 | 3.36 (65 %) | 0.98 | 1.32 |
| B1 | exp | stock | 5380 | 9.7 | 3.7 | 2.25 (62 %) | 0.73 | 0.70 |
| B2 | exp | stock | 2119 | 25.9 | 13.2 | 7.39 (56 %) | 1.37 | 3.91 |
| C1 | main (origin/main f094361d) | stock | 2811 | 13.6 | 5.6 | 4.44 (80 %) | 1.02 | 2.00 |
| C2 | main | stock | 3013 | 17.2 | 7.7 | 4.72 (61 %) | 1.24 | 1.90 |
| D1 | fix (1722-map-view-flight-bodies) | stock | 5153 | 10.6 | 4.1 | 2.01 (48 %) | 0.06 | 0.85 |

Reading: the mod set and the stock install give the same shares (A2 against B1, A1 against B2). Main (C) and experimental (B) match. The fix removes the flight bodies' cost (pn.bodies) from the map view; pose-nodes' share of the process time falls from 56 to 80 % (main and experimental, stock install) to 48 %.

Note: frames in the table are the frames in 60 s of real time, so a smaller count means a slower frame. Process ms per frame is the mean of the profile over frames after warm-up.

## Change

- `godot/Scripts/Boot.cs`: `UpdateFlightBodies(frame)` replaces the direct `_bodies.Update` in `PoseNodes`: while the map is Active the bodies are posed at `MapVesselPoseIntervalMsec` (200 ms); the frame the map closes (or the first frame) they are posed at once.
- `godot/Scripts/Boot.cs`: `-rate-map 1` opens the map at setup of the `launch` script of `-harness physics-rate` (measurement only).

## Checks run

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (both before and after the change).
- `-harness map -site orbit` on the fixed build: exit 0, `failures: []`.
- `-harness physics-rate -rate-script launch -rate-map 1` on the fixed build: passed.
- Quick tier of the Sim and Data test projects: see the hand-back.
