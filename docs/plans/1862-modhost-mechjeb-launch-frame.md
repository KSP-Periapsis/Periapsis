# 1862: modhost, MechJeb's inertial frame (north pole on Z)

## Problem

The stand-in's orbit vectors are world axes (Y up, the north pole is world Y), and the vessel sync maps them to the sim's frame as (x, z, y)
(`Orbit.PeriapsisWorldToInertial`, `NativeModuleProvider.cs`). MechJeb reads its inertial frame from `Planetarium.Zup`, which was the identity
(`X`, `Y`, `Z` unchanged). So MechJeb took the sim's equatorial Y axis as its north pole. A landed craft's ground velocity then leaned north, and
MechJeb's launch heading for inclination 0 came out at 48.97 degrees instead of due east (90 degrees).

## Change

- `Planetarium.Zup` (`modhost/Stubs/Assembly-CSharp/FlightComputers.cs`) swaps Y and Z: `WorldToLocal(r) = (r.x, r.z, r.y)`, the same map as
  `PeriapsisWorldToInertial`. The north pole is now MechJeb's +Z.
- Two tests in `modhost/Tests/NativeVesselMotionTests.cs`:
  - `The_frame_MechJeb_reads_is_the_sims_frame_with_Z_up`: a sim vector mapped to the world as the vessel sync does comes back through `Zup` unchanged.
  - `A_landed_vessels_ground_velocity_has_no_north_component_in_MechJebs_frame`: the ground velocity of a landed body (spin about the pole) has no
    component along MechJeb's north (+Z).

## Checks

- `dotnet test modhost/Tests` filter `NativeVesselMotionTests`: 7 passed (the two new ones included).
- Quick tier, `PERIAPSIS_KSP_INSTALL` set: `Periapsis.ModHost.Native.Tests` 222 passed, `Periapsis.Data.Tests` 1,335 passed, `Periapsis.Sim.Tests`
  6,192 passed, 1 skipped (exit 0).
- `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Harness runs (not a finished verification)

Scenario `editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent` (Kerbal X, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`,
`--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, install copy `KSP-modtest`, temp saves).

- Run 1 (the previous agent, `C:\tmp\p1862-run1`): stopped at UT 13,245 s with no report JSON and no `flight-ascent.png`. The ascent window's
  Engage button was not found (`the ascent window has its engage button` failed), so the ascent guidance was not engaged in the log.
- Run 2 (this plan, 00:52 to 01:07, stopped at the 15-minute cap): the native layer loaded the 35 mod folders listed in run 1's log
  (`PERIAPSIS_MODHOST_NATIVE_MODS`; the first attempt without the list had no native layer and failed at the check). The alarm clock's window opened
  from the autopilot menu; the ascent window opened; the Engage button was again not found. The run reached UT 11,835 s. No report JSON was
  written, so no apoapsis, periapsis or heading was measured. Orbit: not reached in this run.
- Launch heading for inclination 0: not measured in a run. By the frame (the unit test above), the ground velocity of a landed craft has no north
  component, so the heading is due east (90 degrees). The 48.97 degrees figure is the previous identity-frame reading.

## Findings for the next plan

- The ascent scenario's Engage button is missing from MechJeb's ascent window in both runs. Check the window's element list (`windowSet` in the
  JSON) before anything else; it is the first blocker for an ascent measurement.
- `DynamicBatteryStorage` logged "Trying to clear buffer storage" 47,253 times in run 1 (every frame during the flight). It is a likely cause of the
  slow runs (run 2 covered about 160 flight seconds in 15 wall minutes). A log-spam fix belongs in the native host's per-mod log filter.
- The install copy `KSP-modtest` has no `PartDatabase.cfg`, so parts lack drag data (the warning at the start of both runs). It also lives under
  `Repos\KSP`, not `C:\tmp`; it was not deleted by this plan.
- The scenario writes its report only at its end, so a run stopped at a cap loses its samples. Write the samples to the log as they are taken.
