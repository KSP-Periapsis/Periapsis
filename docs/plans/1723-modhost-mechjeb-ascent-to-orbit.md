# 1723: modhost, MechJeb's ascent to orbit (apoapsis overshoot and the dry core at circularisation)

Branch `1723-modhost-mechjeb-ascent-to-orbit` from `origin/experimental-native-modssupport` (288d5bec). Task doc:
`1723-modhost-mechjeb-ascent-to-orbit-task.md`. Follows plan 1713 (explosive node fixed; periapsis -359 km; core dry at 11,965 s; the
propellant budget of the circularisation was the open question).

## Goal
MechJeb's ascent autopilot, run natively by the modhost DLL layer, puts the Kerbal X into orbit with periapsis above 70 km, flown
from the pad by `editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent` (target 80 km).

## Problem
Plan 1713's last run: apoapsis 483 km (target 80 km), periapsis -359 km at the end. The core stage's Mainsail runs dry during the
circularisation burn that starts at 11,917 s. Two questions, in order:
1. Why the apoapsis overshoots the 80 km target by about 400 km. A MechJeb cut-off at its target apoapsis that does not reach the
   engines, or a value it reads from us that differs from the stock game, is our bug.
2. Whether the circularisation has the propellant it needs (per phase, core versus upper stage).

Every value MechJeb reads from us is a candidate: thrust, Isp, mass, resource amounts, stage delta-v, vessel state, orbit (the
stand-in `Orbit` in `modhost/Stubs/Assembly-CSharp/World.cs`, `UpdateFromStateVectors`, `ApA`, `PeA`).

## Findings [C unless marked]
- **The ascent is not the overshoot.** Run 1 (`ascent.samples`, every 2 s): thrust cut at 11,794 s with apoapsis 80,092 m, the target 80 km.
  The craft coasted to apoapsis (11,917 s, 80,044 m) and MechJeb's circularisation burn started there at full throttle (1,500 kN).
- **The burn ran until the core stage was dry.** Apoapsis rose 80 to 709 km and periapsis only -505 to -230 km; the core flamed out at about
  11,965 s and the craft was already descending (altitude 80 to 45 km during the burn). The overshoot is the long burn, not a target miss.
- **The craft lacks the circularisation budget.** At 80 km apoapsis the craft has about 1.1 km/s of horizontal speed (vis-viva from the
  -505 km periapsis); circular speed there is about 2.28 km/s, so the circularisation needs roughly 1.15 km/s. The core stack holds about
  14 t of propellant (1,296 LF and 1,584 Ox at 11,940 s, run 1), roughly 0.45 km/s at its Isp. The upper stage (250 kN) has 2,553 m/s
  vacuum delta-v per MechJeb's stage stats at engage, but it only fires after the core is dropped at 11,965 s, past apoapsis.
- **A real bug on our side, fixed:** MechJeb's `VesselState.mass` is `vessel.totalMass` (MechJeb2 `VesselState.cs`, published source). The
  stand-in's `Vessel.totalMass` was declared and never assigned, so MechJeb read 0 t for every burn estimate (`mass=0` in every dump). After the
  fix the same value reads 121.9 t at 11,917 s.
- **Not checked against stock:** the attitude controller's error was 0.02 to 0.33 rad through the burn (no limit cycle seen in the samples).
  The stage stats' vacuum Isp (313 to 350 s) and thrust (430 to 2,790 kN) were not compared with the stock engine values [H].
- **Separate, not investigated:** the flight report says "command part is gone" when the core stack drops at 11,965 s (run 1 at 11,995 s).

## Outcome (2026-11-16, run 2 with the mass fix)
- Apoapsis 672,080 m, periapsis -442,427 m at the end (11,976 s). Orbit not reached. Harness check "no mod exception" FAILED: 168
  `MechJebModuleAttitudeController` exceptions in `Drive` at `System.Math.Sign`, plus two `MechJebModuleCustomInfoWindow` exceptions (stage stats,
  fuel-flow simulation). Not investigated.
- The fix changes the values MechJeb reads, not the outcome: the craft still cannot circularise on its core stage.

## Solution
Measure first (the ascent samples every 2 s already record apoapsis, periapsis, stage, thrust, and MechJeb's controller fields), then
fix whichever value we expose wrongly. If the craft lacks margin after that, use one with enough delta-v and show MechJeb reaches
orbit; the stock Kerbal X is not changed.

## File Changes Summary
| File | Change | Rationale |
|------|--------|-----------|
| `modhost/Runtime/NativeModuleProvider.cs` | Modify | Sets the stand-in `Vessel.totalMass` from `GetTotalMass()` at each step's vessel sync; MechJeb's `VesselState.mass` reads it (was 0). |
| `docs/plans/1723-*.md` | New | Plan and task doc: findings and outcome. |

## Implementation Order
1. Run the ascent as it is (install copy, the stock `PartDatabase.cfg`), collect the samples and stage lines.
2. Compare each value MechJeb reads from us with what the stock game gives (orbit, thrust, Isp, mass, resources, delta-v).
3. Fix any wrong value we expose, with a test in `modhost/Tests/ModAutopilotTests.cs` or a `Periapsis.ModHost.Native.Tests` unit test.
4. Re-run the ascent; check periapsis above 70 km, or document why not.

## Verification
- Ascent run: apoapsis and periapsis at the end (flight time after the run's sampled span), stage changes, propellant per phase.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`), targeted tests, `Periapsis.ModHost.Native.Tests` with
  `PERIAPSIS_KSP_INSTALL` set.
- 0 new build warnings.
