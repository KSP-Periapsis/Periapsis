# 1882: MechJeb flight button bisect and one ascent (Kerbal X, native mod host)

Branch `1882-mechjeb-button`, from `1880-mechjeb-sim-links` (5c432402). Not pushed, not merged. No code change.

## Goal

Plan 1874 and 1876 found MechJeb's flight toolbar button (`MuMech.MechJebModuleMenu`) missing on 1872 and later, and the
settings files and CKAN mods were ruled out. Bisect with the same settings on `0a64ea6e` (plan 1870) and `f5f785ef` (plan 1872),
then fix the cause on this branch and fly one ascent.

## Setup

- Install `<modtest-install>` (read only). `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`,
  `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` both the full GameData mod list (59 folders and files, from the install's
  `GameData` minus `Squad`, `SquadExpansion`, `ModuleManager.ConfigCache`, `ModuleManager.ConfigSHA`, `ModuleManager.Physics`,
  `ModuleManager.TechTree`, `Custom_FARAeroData.cfg`; the list is 60 entries with `999_Scale_Redist.dll` included, which is the count the
  coordinator gave for plan 1870's list. The exact 60-entry string of plan 1870 is not written in any doc on the branches).
- Launch: `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent -mod-log info`, `--max-fps 30`,
  `--audio-driver Dummy`, `--log-file <out>/godot.log`, fresh `-saves`, `-content-settings` and TEMP under `C:/tmp/p1882-*`.
  Each run capped at 10 minutes (`timeout 600`).

## Results

| Run | Tree | Exit | Ascent samples | Last sample | MJ button in flight |
|---|---|---|---|---|---|
| A | `0a64ea6e` | 124 (cap) | 75 | t=11805, ap 80,067 m, pe -437,600 m, throttle 0 | yes (screenshot) |
| B | `f5f785ef` | 124 (cap) | 61 | (not extracted) | yes (screenshot) |
| Fix | `5c432402` (1880, this branch) | 124 (cap) | 57 | t=11778, ap 28,217 m, pe 51,669 m, throttle 1.00 | not checked (see below) |

- The button check is the flight screenshot `flight-mechjeb-ker.png` in each run folder. Both A and B show the `MJ` tile in the
  right tool rail and the MechJeb 2.15.4 window list open. The log has no line containing `MechJebModuleMenu` in either run, so the
  log search gave no evidence either way.
- **Bisect verdict:** in this environment both `0a64ea6e` and `f5f785ef` show the button. The regression reported in plans 1874 and
  1876 was not reproduced, so there is no change in `git diff 0a64ea6e f5f785ef` to fix. The 1874/1876 runs may have differed in
  environment (mod set, launch order, or the 1876 settings/CKAN checks); this bisect did not reproduce their conditions.
- **Ascent:** the 10-minute wall-clock cap is the limit. On the fix branch the samples reached game time t=11778, about 84 s of
  flight, so no circularisation start, cutoff, or final apoapsis or periapsis was reached. The target (periapsis above 70 km,
  apoapsis 80 to 120 km) is not tested here. Run A reached apoapsis 80,067 m at t=11802 with throttle 0 and periapsis still
  -437,600 m, which is the same shape as plan 1870 (the burn cut at apoapsis) but was not followed to circularisation.
- The fix tree built with 0 warnings and 0 errors (`dotnet build godot/Periapsis.Godot.csproj`).

## Not done

- Circularisation, cutoff and closed orbit: need a longer run than the 10-minute cap (the harness ran about 84 s to 90 s of flight
  game time in 10 minutes).
- The button in the fix tree's flight was not separately checked; the bisect screenshots cover `0a64ea6e` and `f5f785ef`.
- The 1874/1876 regression is not explained by this bisect.
