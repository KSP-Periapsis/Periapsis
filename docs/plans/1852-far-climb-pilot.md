# 1852: a climb-and-hold pilot for the FAR and our-aero flight tests

**Status:** done. Both `modhost/Tests/FarFlightTests.cs` climb cases are unskipped and pass. Branch `1852-far-climb-pilot`, based on `1847-mod-integration`. Plan 1824 step 2 is closed by this plan; its doc is not edited here.

## Why the old pilot failed

Plan 1824 found two causes. With the stability assist on, the trim cancels a sustained pitch input, so the craft sinks regardless of the stick. With the assist off, the old pilot was a single altitude loop (proportional on altitude, damping on climb rate) that wrote the elevator directly, so it had no pitch-angle loop to hold a commanded attitude.

## The pilot

Assist off. The throttle holds 150 m/s (the same rule as `Level`). Start: level, trimmed flight at 1,000 m and 150 m/s, gear up, the Aeris 4A (Plane355 fixture).

- **Outer loop (altitude):** target pitch angle = `kh * e - kv * Vs + ki * I`, with `e` the altitude error to 1,300 m, `Vs` the vertical speed, `I` the integral of `e` (clamp 20,000 m s), clamped to +-15 deg.
- **Inner loop (pitch):** elevator = `kt * (target pitch - pitch) - kq * (nose-up rate)`, clamped to +-1. `FlightControls.PitchRate` is nose-down positive, so the pitch argument passed is the negated elevator.

Gains: `kh` 0.05 deg/m, `kv` 0.5 deg per m/s, `ki` 0.003 deg per m s, `kt` 0.5 elevator per deg, `kq` 0.05 elevator per deg/s.

The tuning probe ran on our aero first (sim fixture, no mod host). It was a temporary file and is not in the commit. The FAR case then used the same gains.

## Tuning on our aero (sim probe, 90 s, no mods)

Stick clamp +-0.5 for this grid; the elevator never went above 0.14 on our aero, so the later clamp change does not affect it. "Reach 1,300" is the time the altitude first reached 1,300 m. "Hold" is the altitude range from 60 to 90 s.

| kh | kv | kt | kq | ki | reach 1,170 m | reach 1,300 m | hold 60 to 90 s | result |
|---|---|---|---|---|---|---|---|---|
| 0.05 | 0.5 | 0.1 | 0.05 | 0.001 | 18.1 s | 51.8 s | 1309 .. 1317 m | passes |
| 0.05 | 1.5 | 0.1 | 0.05 | 0.001 | 31.3 s | 66.9 s | 1282 .. 1340 m | misses 60 s |
| 0.05 | 0.5 | 0.2 | 0.05 | 0.001 | 17.1 s | 47.3 s | 1316 .. 1321 m | passes |
| 0.05 | 1.5 | 0.2 | 0.05 | 0.001 | 30.0 s | 64.1 s | 1289 .. 1345 m | misses 60 s |
| 0.1 | 0.5 | 0.1 | 0.05 | 0.001 | 9.9 s | never | 1293 .. 1295 m | misses 1,300 m |
| 0.1 | 1.5 | 0.1 | 0.05 | 0.001 | 17.9 s | 62.8 s | 1298 .. 1310 m | misses 60 s |
| 0.1 | 0.5 | 0.2 | 0.05 | 0.001 | 9.4 s | never | 1297 .. 1298 m | misses 1,300 m |
| 0.1 | 1.5 | 0.2 | 0.05 | 0.001 | 17.3 s | 57.8 s | 1302 .. 1314 m | passes |
| 0.05 | 0.5 | 0.2 | 0.05 | 0.003 | 12.9 s | 24.6 s | 1293 .. 1355 m | passes |
| 0.05 | 0.5 | 0.5 | 0.05 | 0.001 | 16.5 s | 44.8 s | 1320 .. 1324 m | passes |
| 0.05 | 0.5 | 0.5 | 0.05 | 0.003 | 12.6 s | 24.1 s | 1293 .. 1355 m | passes (chosen) |

The integral clamp was 20,000 m s in the last two groups and the first eight. A first grid with clamp 3,000 held 1,076 to 1,145 m and never reached 1,300 m, which showed the integral was saturating.

Chosen: `kt` 0.5 and `ki` 0.003 (fastest to 1,300 m, hold inside the band).

## FAR: three runs of the same pilot

Run alone (`--filter` on the full name), `PERIAPSIS_MOD_CORPUS` on a small copy (see Test notes), 90 s, 60 Hz.

| run | gains | elevator clamp | reach 1,300 m | hold 60 to 90 s | pitch at 60 s (target) | AoA at 60 s | result |
|---|---|---|---|---|---|---|---|
| 1 | kt 0.2, ki 0.001 | +-0.5 | 62.3 s | 1,297.4 .. 1,311.8 m | 4.35 deg (6.51) | 3.93 deg | fails the 60 s limit |
| 2 | kt 0.2, ki 0.001 | +-1.0 | 69.7 s | 1,291.1 .. 1,307.2 m | 4.34 deg (6.51) | 3.93 deg | fails the 60 s limit |
| 3 | kt 0.5, ki 0.003 | +-1.0 | 25.9 s | 1,294.4 .. 1,355.3 m | 3.13 deg (4.22) | 4.09 deg | passes |

Runs 1 and 2 show the cause: the elevator sat at 0.43 to 0.44 for the climb (0.50 at the clamp in the first 5 s of run 1), and the pitch stayed about 2 deg below its target. That steady error is the elevator the FAR climb needs, multiplied by the pitch gain. Widening the clamp (run 2) changed nothing, so the clamp was not the limit; raising the pitch gain to 0.5 (run 3) brought the error down to about 1 deg and the climb under 26 s. Run 3 overshoots to about 1,375 m near 45 s, then settles and sinks back to 1,294 m at 90 s. That stays inside the band.

## Our aero, final code

| case | reach 1,300 m | hold 60 to 90 s | AoA range (60 to 90 s) | elevator (60 to 90 s) |
|---|---|---|---|---|
| our aero, final gains | 22.8 s | 1,291.5 .. 1,354.3 m | 1.8 .. 1.9 deg | 0.14 |
| FAR, final gains (run 3) | 25.9 s | 1,294.4 .. 1,355.3 m | 3.7 .. 4.1 deg | 0.22 .. 0.51 |

FAR holds about 2 deg more AoA than ours at the same speed and height. The test does not measure lift or drag, so the cause of that difference is not established here. Both reach the band, so the FAR-vs-ours lift and drag comparison the plan asked for in case of failure is not needed.

## Test notes

- Both climb cases run with `PERIAPSIS_KSP_INSTALL` set to the reference install and `PERIAPSIS_MOD_CORPUS` set to a copy of only the folders the test reads (`GameData/Squad/Parts` without textures, `PartList`, `DMagicOrbitalScience/Plugins` (the corpus check needs it), `FerramAerospaceResearch`, `ModularFlightIntegrator`, `000_Harmony`, `KSPCommunityFixes`, `ModuleManager.4.2.3.dll`, `Custom_FARAeroData.cfg`, `Physics.cfg`, `Ships/SPH/Aeris 4A.craft`, plus `KSP_x64_Data/sharedassets9.assets`, which the stock body catalogue reads). The copy was deleted at the end.
- The sim probe used `Plane355.Make()` (gear up, then 8 s at 5,800 m), then the stage press, then `Place(1,000 m, 150 m/s)`. `FarFlightTests.Create` stages before the gear. Both give the same start state.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines: Data 1,335 passed; ModHost 189 passed; Sim 6,192 passed, 1 skipped (`ModCompatibilityDocTests`, an existing skip).
- Warnings: a no-incremental build of the ModHost test project has one warning, `CS8600` in `KopernicusStandInTests.cs` line 49. That file is not touched by this plan, so the warning predates the branch.
