# 1700: modhost, the autopilot's frozen attitude at circularisation (frame fix; flameout open)

Branch `1700-modhost-mechjeb-frozen-attitude` from `origin/experimental-native-modssupport` (eee843bb, plan 1695), squashed onto it.
Task doc: `1700-modhost-mechjeb-frozen-attitude-task.md`. Follows plan 1689 (circularisation never burns, attitude error frozen at 158 degrees)
and the 1693 attempt (not committed; its diagnostics are part of this change).

## Goal
1. Find why MechJeb's attitude error freezes at 158 degrees when circularisation takes over at apoapsis, and fix it.
2. Circularise to a periapsis above 70 km on the Kerbal X ascent (`-mods-autopilot ascent`).

## Findings [C unless marked]
- **The freeze is a frame fault.** At apoapsis MechJeb's attitude reference changes from `SURFACE_NORTH_COT` to `INERTIAL_COT`. Its desired vector and
  attitude error then froze at exactly 158 degrees while the sim quaternion kept changing (switch trace, run 1: `_desired` = `_error` =
  (-0.32, -0.79, 2.94), `attitudeError` = 158.25). `INERTIAL` is MechJeb's world frame. The stand-in's world was the active vessel's assembly frame
  with the active vessel unrotated (plan 1617), so the world turned with the craft and the target could not be reached.
- **The sim was not dead.** Torque was applied; the craft spun at 0.037 rad/s. Electricity (EC 904 to 930 of 950), monopropellant (30 of 30) and the
  physics rate were ruled out by the trace. The 1693 coasting test was invalid (its fixture has no torque source).
- **The rate a module reads is vessel-relative [C, from MechJeb's source].** `MJAttitudeController.cs` (2.15.4.0, lines 166 to 193) takes the rate
  feedback from `Ac.Vessel.angularVelocity` with no transform, and its error `_error` is in vessel axes. KSP defines `Vessel.angularVelocity` as
  vessel-relative. So the stand-in gives the assembly-frame rate: the body rate through the body-to-assembly reflection, negated
  (`ExternalVesselState.AssemblyAngularVelocity`, the plan 1680 sign, measured). It is not turned into the world.
  - Runs with the rate turned into the world failed: run 2 (sign flipped) spun to 0.9 rad/s and the craft fell; run 3 (rotated) had 0.35 rad/s one
    step after lift-off and fell by 11,711 s.
  - Run 4 onward (unrotated) ascends to 80 km.
- **The frame fix.** The world is the inertial frame with Y and Z swapped (`NativeWorld.ToWorld`), as the original's is; every vessel, the active one
  included, takes `LookRotation` of its assembly axes; the orbit mappings are the swap. Parts sit under the vessel transform, so the rotation composes
  with their poses. This is the frame the original uses; plan 1617's world-equals-assembly was a workaround for the missing vessel rotation (its
  "directions from a part" property holds again with the rotation).

## Outcome (2026-11-15)
**The freeze is fixed. The circularisation burn starts and raises periapsis; the 70 km target is NOT met, because the core stage flames out.**
- Ascent (run 4, the current code's first full run): apoapsis 80,040 m at about 11,797 s, periapsis -501,947 m.
- Circularise burn (run 4): 1,500 kN at full throttle from 11,917 to about 11,963 s. Periapsis rose from -501,947 m to -132,440 m at 11,961 s and to
  -67,075 m at 11,965 s, still negative.
- The core stage then dropped (run 4: stage 3 to 1 at about 11,964 s; run 6, the same configuration: stage changes at 11,969.34 s and 11,969.84 s, the
  stage-3 decoupler separating the engine stack), leaving a 250 kN stage that pushed apoapsis to 2.3e6 m (escape in run 4). Circularising needs about 1.1 km/s here (Vis-viva: 1,143 m/s at apoapsis, 2,279 m/s circular).
- The flameout cause is NOT found. The engine's ignition state (`ign=True`) and the pools (LiquidFuel 1,564/5,040, Oxidizer 1,911/6,160 at 11,950 s)
  say the tanks were not empty. MechJeb's autostage decided the stage was burned out using its own fuel-flow model, which reads our crossfeed sets
  (`PeriapsisRebuildCrossfeed`: a part and its parent share a set only when both have `fuelCrossFeed`). Next step (follow-up plan): read the install's
  `fuelCrossFeed` values for `liquidEngine1-2` and the Rockomax32 tanks (no stock engine config was located with that name; the ReStock patch has no
  crossfeed line), and dump each part's crossfeed set and `EngineHasFuel()` at the stage change (the `STAGE` lines of the switch trace are the hook).
- Harness check exit 1 on run 4 and run 6: "the ascent raised the apoapsis above the atmosphere" (the escape orbit).

## Tests
- `AngularRateFrameTests` (new, Sim): a reaction-wheel torque integrated through `AttitudeState.Integrate` gives a body rate; the vessel-relative rate
  equals the reflected body rate with the sign; the world rate (the vessel's rotation applied to it) equals the physical rate (the body rate turned by
  the attitude, swapped and negated); the maps are inverses. Passes.
- `NearFutureSolarFromDllTests` (1617, install and mod corpus): skipped without `PERIAPSIS_MOD_CORPUS`. Run with it set to the install copy: passes
  (charges like the port, the solar direction through the vessel's rotation).
- Native modhost project: 48 passed, 0 failed.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,349 passed; ModHost 48 passed; Sim 6,153 passed, 1 skipped. Three
  `Passed!` lines, exit 0.
- Warnings: `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not done
- The core flameout at 11,963 s (above). Next plan.
- The angular-velocity mapping is derived from MechJeb's source, not from a measured world-rate test: the body's rate flips sign every ~2 s, so the
  sampled world rate averages to zero and cannot confirm the sign by numbers.
- The switch-trace and stand-in diagnostics (EditorCheck.AutopilotAscent.cs, `DumpStandIn`'s `numWorld`) stay as harness diagnostics; `numWorld` is
  not a reliable check (see above) and may be removed.
