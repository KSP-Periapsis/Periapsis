# Plan 1795: Near Future follow-ups, SCANsat and Kerbal Engineer on the native host

**Status:** done in part (see Outcome). **Branch:** `mod-scansat-native` (from `experimental-native-modssupport` at d01f48c0), squashed into `experimental-native-modssupport`. Never `main`.

## Goal

1. Near Future: the curved solar panel's `Start` NullReferenceException (plan 1792's open entry), and the status words of the Near Future, SystemHeat, DeployableEngines and KerbalActuators rows set from measured results.
2. SCANsat through its own DLL: a scanner in orbit fills its coverage, the coverage survives a save and a load, its windows draw.
3. Kerbal Engineer through its own DLL: its readouts are up in flight and its build overlay draws.

## Change

- `sim/Presentation/DemoFreePlaySession.cs` (`Create`): when a provider is set and a craft is loaded, the provider gets the system's bodies before the craft's
  part-scale probe. The probe runs a throwaway part's modules (their `Start` too) while the craft loads, before the first step supplies the bodies
  (`EnsureExternalHosts`). The hub and the editor already supply bodies before a flight; a flight started on its own did not. Measured: `Start` read
  `Planetarium.fetch.Sun`/`FlightGlobals.Bodies` as null (`bodies=0` at the throw), and supplying the two stand-in bodies first removed the exception.
- `modhost/Tests/ScansatFlightTests.cs`: the scanner is found on its own stand-in vessel (`NativeWorld.Vessels`), and the orbiting vessel is the one that
  holds it (`part.vessel`). The active stand-in is the one at the pad (0 m, no orbit), so the test measured nothing before.
- `sim/Docs/ModCompatibilityNotes.cs`: rows for NearFutureElectrical, NearFutureSolar, NearFuturePropulsion, SystemHeat, DeployableEngines,
  WildBlueIndustries (the Kerbal Actuators pack), SCANsat and KerbalEngineer set from the native results (Works, or the scope named).
- `docs/43-mod-compatibility.md` regenerated from the mod copy (`tools/modding-doc.ps1 -Mods <copy> -Write`).
- `tests/Periapsis.Sim.Tests/ModCompatibilityDocTests.cs`: the table test pins SCANsat's row to its new status word.
- `docs/plans/known-bugs.md`: the Near Future Solar entry deleted (solved).

## Outcome

Mod copy: `C:\tmp\sc1-modtest` (own copy of the install's GameData, `PartDatabase.cfg` from the reference install). Both env vars point at it.

| Check | Result |
|---|---|
| `NearFutureSolarFromDllTests` (the NRE) | pass: 9.9 EC in 1 s at 60 degrees of sun, 18.9 at 20; zero exceptions (was the NRE) |
| Near Future, SystemHeat, DeployableEngines, KerbalActuators native tests (10) | 10 of 10 pass |
| `ScansatFlightTests` (4) | 4 of 4 pass (the scanner-in-orbit test and the save/load test failed before the vessel fix) |
| `FlightComputerModsTests` (Kerbal Engineer, 4) | 4 of 4 pass |
| `ModCompatibilityDoc` and `ModdingSurfaceDoc` (9) | 9 of 9 pass |

Checks run for this Outcome: ModHost.Native quick tier 109 of 109 passed; Data quick tier 1320 of 1320, Sim quick tier 6188 of 6188; the targeted
`ScansatFlightTests` and `FlightComputerModsTests` 8 of 8 (with `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to the mod copy); `dotnet build
godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors. `ScansatFlightTests.FlyInOrbit` takes its run folder from `CorpusCopy.RunRoot`, not
`Path.GetTempPath`. Pictures (harness `-harness scansat-flight`, 1152x648, `--max-fps 30`, default sun): `scansat-flight-map.png` (40 s),
`scansat-flight-engineer.png` (46 s), `harness-scansat-flight.png` (the last frame); a scanner craft in a 100 km orbit around the home body.

Notes on the measurements:

- The 20-degree solar value (18.9) is higher than the 60-degree one (9.9). The earlier comment said the 20-degree sun makes less; it is not asserted, and the
  comment is corrected.
- A flight-started test with no hub has the bodies missing when the craft loads; the fix is in `Create`, not in the test.

Not done in this plan:

- SCANsat's map window in a flight: the harness scenario `scansat-flight` (100 km orbit, the scanner craft, `startScan` through the module, the rail button
  pressed at 5 s) runs to the end with no engine error and the button press is accepted, but the picture at 40 s shows a narrow titled SCANsat panel at the top
  right with no map painted. Not solved here; the window's content is open.
- The tool rail is clipped at the bottom edge at 1152x648: its last buttons (SCANsat's among them) sit under the viewport edge.
- Kerbal Engineer's readouts in a flight: the 46 s picture shows the Flight Engineer 1.1.9.5 panel (ORBT, SURF, VESL, HEAT, BODY, BURN, RDZV, LAND check boxes)
  up beside the navball, its readouts (the orbit and surface sections) drawn with the stock HUD. Its numbers were not read back from the picture.
- The KerbalActuators pack: only the turboprop's propeller is tested. Its hover and rotor controllers, light and magnet controllers, sample arm and crane are not measured.
