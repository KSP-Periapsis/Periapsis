# Plan 2096: seven Sim tests failing in the mod branch's full suite

**Status:** done: six fixed in code, the seventh settled by the owner's decision (see Decision).
**Fixes:** the known-bugs entry "Mod branch: 7 Sim tests fail in the full suite" (deleted), and its follow-up entry "A plane under assist overshoots 1.09 degrees
through the airflow after a 5 degree sideslip" (deleted 2026-11-29).

## Problem

The full suite on `experimental-native-modssupport` (before plans 2093 and 2094 as well) failed 7 Sim tests. Checked against `origin/main` (f237a420) in a second worktree:
the three flight tests fail on main with the same numbers; the four scan tests only fail where the SCANsat port is gone (plan 1728, which is on this branch's history and main's).

## Causes and changes

**ScanCoverageFlightTests (4 tests).** The fixture part named the module `SCANsat`, whose definition lived in `mods/SCANsat`; plan 1728 removed that project, so no
scanner module was registered, the session found no scanner and the coverage list was empty. The tests check the generic scan layer (warp invariance, altitude gate,
part window row, save round trip), which is still core. Change: the fixture registers its own `FlightScannerDefinition` (module `TestFlightScanner`, the same keys and
the same readout as the removed port) in the test constructor and unregisters it in `Dispose`. The tests that exercised the port's own start/stop action and stopped
flag were already deleted by plan 1728.

**JetAltitude368Tests.Climb_at_capped_speed_levels_off_where_lift_runs_out and PlaneHandling355Tests.A_sharp_full_elevator_pulse_settles_with_a_slight_overshoot.**
Bisected on main: both pass at 6bd60400 and fail from plan 2083 (d91fd6d2, `ControlHandover`). Switching off only the press ramp / release handover makes both pass
(the 0.15 s actuator lag is not the cause: with it at about zero they still failed). The release decel of 0.3 rad/s^2 starts from the measured rate, so a pitch
command that falls in size (the jet test's pilot loop, or a released elevator pulse) is slewed for a second or more: the pilot's loop gets that lag, the jet dove
(AoA -8, into the ground at t = 80 s) and the pulse overshot its release attitude by 12.4 degrees against 3.5. Plan 2083 wrote the ramp to spare a tall stack's
joints; it did not look at planes. Change (`FlightControls.ControlTorque`): an axis an aerodynamic surface answers (`surfaceAuthority` above zero on it) keeps the
stick as given; every other axis ramps as before. This is a judgement on plan 2083's design, so it is stated here for the owner.

## Decision

**PlaneHandling355Tests.With_assist_on_the_sideslip_does_not_swing_through_the_airflow** (1.09 degrees against 0.3) failed on main too. Bisect: passes at 6bd60400,
fails at 600ea5c2 (plan 2062: hold time constant 1.0 to 0.5 s, gimbal and wheels share the demand), and the later hold rework (d7f3e726) keeps it failing. It is the
yaw hold of the stability assist, which plan 2062 made stiffer on purpose for a rocket under FAR. The owner, 2026-11-29, chose "Accept about 1°" over a softer hold:
the test's bound is now 1.25 degrees (1.09 measured, with a margin); the hold is unchanged.

## Outcome

- `ScanCoverageTests` (both classes) 15 of 15 pass; `JetAltitude368Tests`, `PlaneHandling355Tests` (except the sideslip one), `ControlHandover2083Tests`, `Pivot2088Tests`, `SasHold2062Tests` pass.
- Quick tier: Data 1388, ModHost.Native 567 (8 skipped), Sim 6248 (1 skipped), 0 failed.
- `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
- Not run: the full suite (the orchestrator's).
