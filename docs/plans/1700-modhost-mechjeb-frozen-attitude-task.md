# 1700 task: modhost, the frozen attitude at circularisation (frame fix)

Plan: `1700-modhost-mechjeb-frozen-attitude.md`. Branch `1700-modhost-mechjeb-frozen-attitude` from `origin/experimental-native-modssupport`.

## Blocks
- [x] Trace the freeze: switch trace per frame at apoapsis (sim attitude, body rate, wheel and RCS torque, pools, stand-in frames, MechJeb fields).
- [x] Frame fix: inertial world, every vessel rotated by its attitude (`NativeModuleProvider.Step`), orbit mappings the swap.
- [x] Angular velocity: derived from MechJeb's source (`MJAttitudeController.cs`, vessel-relative); `ExternalVesselState.AssemblyAngularVelocity`.
- [x] Reaction-wheel test for the rate mapping (`AngularRateFrameTests`, Sim).
- [x] `NearFutureSolarFromDllTests` runs with `PERIAPSIS_MOD_CORPUS` set to the install copy: passes.
- [x] Quick tier: Data 1,349; ModHost 48; Sim 6,153 (1 skipped). Three `Passed!` lines, exit 0.
- [x] Warnings: 0 (solution and Godot, `--no-incremental`), 0 errors.
- [ ] Core flameout at 11,963 s: NOT done (follow-up plan; lead: `fuelCrossFeed` of `liquidEngine1-2` and the Rockomax32 tanks, and the crossfeed sets).
- [ ] Periapsis above 70 km: NOT met (periapsis -67 km at its best, then the stage drop).

## Runs (`editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`, native MechJeb, install copy with stock PartDatabase.cfg)
- Run 1 (the 1693 diagnostics, origin frame): ascent to 80 km; attitude error frozen at 158 degrees from 11,862 s. Switch trace read.
- Run 2 (inertial world, rate sign flipped): spun to 0.9 rad/s, fell at 11,701 s.
- Run 3 (inertial world, rate rotated into the world): 0.35 rad/s at 11,695 s, fell by 11,711 s.
- Run 4 (inertial world, vessel-relative rate, as now): ascent to 80,040 m; circularise burn 11,917 to 11,963 s; periapsis -67,075 m at 11,965 s; stage
  drop; escape apoapsis 2.3e6 m (exit 1, the apoapsis check).
- Run 5: discarded (stale binary: the build had failed, so the stage trace and numWorld were not in it).
- Run 6 (current code, verified build): same configuration; STAGE lines at 11,940, 11,969.34, 11,969.84. Stage-3 engine stack separated at 11,969.34.
  numWorld read zero: the body rate flips sign every ~2 s, so the sampled world rate averages to zero (not a sign check).

## Harness diagnostics (kept, not product)
- `EditorCheck.AutopilotAscent.cs`: `SwitchTraceLine` (per frame, 11,940 to 11,990 s), `STAGE` lines with `DumpActiveVesselParts`, the 1693 attitude trace
  and electric sample.
- `NativeModuleProvider.Autopilot.cs`: `DumpStandIn` (stand-in frames, reference vectors, `numWorld`).
- `DemoFreePlaySession.cs`: `LastRcsTorqueBody`.

## Not done
- The flameout cause (above). Crossfeed flags and each part's crossfeed set at the stage change are the next checks.
- The numeric world-rate check (`numWorld`) cannot resolve the sign at 2 s sampling; remove or replace it with a per-physics-step measurement.
