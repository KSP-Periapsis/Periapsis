# Plan 1854: a Firespitter wheel plane for the wheel brakes and ground steering

Branch `1854-firespitter-wheels` from `1847-mod-integration` (707cea72). Picks up the parked items of plan 1810 (brakes, ground steering) and
plan 1817 (the bench biplane's rest, roll and brake), which both lacked a properly built Firespitter plane to measure on.

## Goal

A tricycle Firespitter plane on the runway, built as a craft file, that shows in a harness flight:

1. brakes on at full throttle hold it still;
2. brakes off at full throttle it rolls;
3. the steer input turns it (heading change over 10 s at 10 m/s);
4. the wheel force and steer readouts.

## Done in this plan

| Item | Result |
|---|---|
| CS8600 warning, `modhost/Tests/KopernicusStandInTests.cs` | Fixed. The caller checks its `string?` root and passes `string.Empty` for a missing one (the stand-in reads both as "no presets"). The stub project is not nullable-enabled, so its parameter stays `string`. Build: 0 warnings (see the Godot build line below). |
| Craft `tools/bench/firespitter-wheel-plane.craft` | New, hand-written in the craft format from `tools/bench/firespitter-biplane.craft`. Cockpit, engine with propeller (`FS_BiplaneEngine`), tail fuselage, two wings (`FS_BiplaneWingMain`), a nose steering gear (`FSfighterLandingGear`, `FSpartTurner`) at z +1.4, and two main gears (`FSbiplaneGear`) at z -0.5, so the centre of mass is ahead of the mains. Part names read from the mod's part configs; no craft content copied from the install. The cockpit carries 20 LiquidFuel. |
| Harness scripts `wheel-hold`, `wheel-roll`, `wheel-steer` in `godot/Scripts/Harness/Flight/PhysicsRateCheck.cs` | New. `-harness physics-rate -rate-script wheel-hold|wheel-roll|wheel-steer -site runway -craft <plane>`. Full throttle and one stage press; hold keeps the brake on; roll keeps it off; steer cuts the throttle at 10 m/s and holds `SteerPositive` for 10 s. The report has a `wheels` block: speed at start, end and max, the distance (speed integrated over the 10 s), the signed heading change and the brake state. |
| Godot head build | 0 warnings, 0 errors (`dotnet build godot/Periapsis.Godot.csproj`). |

## Measurements (not a valid brake or steer test yet)

All runs: `-site runway`, `-install <modtest-install>` with the 1854 mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`,
`--max-fps 30 --audio-driver Dummy`, fresh `-saves` and `-content-settings` under `C:/tmp/p1854-*`.

| Run | Craft | Brake | Distance in 10 s | Speed start / end / max (m/s) | Heading change |
|---|---|---|---|---|---|
| wheel-hold | first version, cockpit without fuel | on | 0.75 m | 0.52 / 0 / 1.3 | -1.39 deg |
| wheel-roll | first version, cockpit without fuel | off | 0.58 m | 0.40 / 0 / 1.28 | -1.37 deg |
| wheel-roll | with 20 LiquidFuel in the cockpit | off | 0.60 m | 0.40 / 0 / 1.28 | -1.37 deg |

The plane does not accelerate at full throttle with the brake off, so the hold run's zero motion says nothing about the brakes: a plane with no
thrust stays put with or without them. The screenshot (`C:/tmp/p1854-out/roll2/harness-physics-rate.png`) shows the plane at "Landed, Runway" at
radar altitude 2 m with the speed at 0.0 m/s; the craft is not framed in the picture.

**Blocker (open):** the Firespitter propeller engine (`FSengine`, `maxThrust` 25, `resources = LiquidFuel,0.066;IntakeAir,1`) produces no thrust at
standstill in this harness run. Not yet confirmed which: the stage press (`istg = 0` on the engine), the intake air at standstill (`IntakeAir` from
`ModuleResourceIntake`), or the propeller module's own gating. The next step is a per-part readout of the engine's `isEnabled`, `thrust`, the
`IntakeAir` amount and the cockpit's LiquidFuel during the first 3 s (a `PartStateCheck`-style probe, not a guess). The `wheel-steer` run was not
made: it waits on the 10 m/s that the plane cannot reach.

## Not measured

- Wheel force readouts: the physics-rate report has no per-wheel force; the harness would need a readout of the mod wheel's contact.
- Steer readout: the gear's `FSpartTurner` transform angle is not in the report (plan 1810 measured it on the fighter tail-gear craft).
- Brake stop distance from speed: needs the roll (the blocker above).

## Verification

- `godot/` build: 0 errors, 0 warnings.
- Quick tier (`PERIAPSIS_KSP_INSTALL` set to the main install): three `Passed!` lines, 0 failed. ModHost.Native 189, Data 1335, Sim 6192 (1 skipped).
- Build warnings: 0 in the quick-tier build output and in `godot/Periapsis.Godot.csproj`.
- Harness numbers: the three rows above (run folders under `C:/tmp/p1854-out` removed after the run).
