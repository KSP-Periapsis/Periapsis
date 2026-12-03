# 1874: MechJeb ascent to a closed orbit, run of the 1872 cutoff

Branch `1874-mechjeb-closed-orbit`, from `1872-mechjeb-cutoff` (f5f785ef). Not pushed, not merged. No code change: the
`ManeuverNode.GetBurnVector` fix of plan 1872 was run once in the game, and the run did not reach the ascent.

## Goal

Run the MechJeb ascent once with the 1870 settings and the 1872 code: the remaining-burn cutoff at circularisation
(`ManeuverNode.GetBurnVector`, World.cs). Target: closed orbit, periapsis above 70 km, apoapsis 80 to 120 km.

## Run 1 (1872 code, 1870 settings): no ascent flown

Settings: `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=MechJeb2,MechJebForAll,ModuleManager.4.2.3.dll,000_Harmony,KerbalEngineer,001_ToolbarControl,000_ClickThroughBlocker`,
`PERIAPSIS_QUALITY=0`, `--max-fps 30`, `--audio-driver Dummy`, `-mod-log info`, `-install <modtest-install>` (read only),
`-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`, fresh `-saves`, `-content-settings`, `-out` and TEMP under `C:\tmp\p1874-r1`.
Launched in the shell's foreground (not the `-foreground` flag; the repo rule forbids it). It exited on its own with code 0; wall time not recorded.

What happened:

- The craft sat on the pad, landed, for the whole run: `alt=78`, `landed=True`, `thrust=0kN`, `throttle=0.00`, `ap=NaN`, `pe=0`, from the first
  sample (t=11720) to the last (t=12305). `mjThr=NaN` in every sample: MechJeb never gave a throttle, so nothing was commanded.
- The autopilot never started. The flight check `-mods-autopilot` failed at each step: the ascent window never opened ("the ascent window opened from
  the menu" and "the ascent window opened"). The flight's toolbar listed only `KerbalEngineer.Flight.FlightAppLauncher`; MechJeb's toolbar button
  (`MuMech.MechJebModuleMenu`) never appeared, so the menu press had nothing to click, and the Engage check failed with "no ascent window".
- MechJeb loaded (`MechJeb2 2.15.0.0` checker and assembly lines are in the log). Modhost warnings: the KerbalEngineer asset bundles are
  "serialized file version 15 not handled (17 to 21 are)", and `PartDatabase.cfg` is missing from the install (most parts no drag data), as in 1870.
- The `[part-names]` line never appeared: `blankParts=0` and `parts=70` in every sample.
- No orbit was reached, so the target was not tested. The cutoff fix is neither confirmed nor refuted by this run.

Why the cutoff was not exercised: this is a launch failure before the ascent (no MechJeb toolbar button in flight), not the burn. Its cause is not
identified from this log; the ascent check's own window-open step was the first to fail.

## The 1870 vs 1872 periapsis discrepancy (t about 11929)

- Launch time differs between the runs: 1870 and 1872 first sampled at UT 11694; this run's hub entry was UT 11673 and its first sample UT 11720. The
  the cause of the different launch UT is not established from the logs.
- The 1870 run's engines were on again from about t=11911 (its table: "burn again from about t=11911"); 1872's burn began at t=11955 (node time about 11953).
  A likely reason for the 70 km against -350 km at the same UT: 1870 had been burning for about 20 s by t=11929 and 1872 had not started. That is
  inferred from the two tables, not checked against a sample at t=11929 of the same run. The remaining-burn read only ends a burn, so it cannot start one.
- The 1870 figure was not reproduced by 1872 at any time, and this run (1874) never flew.

## Next

- Find why MechJeb's toolbar button is missing in the flight scene before the ascent check (the window/toolbar readiness of ToolbarControl in the
  flight scene; `flight-mechjeb-ker.png` in the run folder is not viewed yet).
- Then one run of the same settings to test the cutoff.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (before the run; no code changed since).
- Quick tier: not run, no code changed.
