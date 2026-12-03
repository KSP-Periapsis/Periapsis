# 1902: MechJeb's circularisation node is 931 m/s where the live orbit needs 714 m/s; the late ignition is not a fault

Branch `1902-mechjeb-ignition-lead`, from `1900-mechjeb-burn-cutoff` (f3b2d89e). Not pushed. No fix: the cause is not found.

## Goal

Plan 1900 found the circularisation burn starts about 27 s after its node, where MechJeb's lead should start it about 13 s before. The aim was to
find that lead's cause and make a full ascent end with apoapsis and periapsis in 80 to 120 km.

## Result

1. **The late ignition is not a fault.** MechJeb's ignition is the node UT minus half the burn. The node is at the apoapsis (UT 11946.2), so the
   ignition at UT 11934.2 is node minus about 12 s, which is right. Its lead (LEAD at 11932.2, BURN with throttle 1.00 at 11934.2) runs on
   schedule, with no lag in throttle, warp or UT. Plan 1900's "node placed at 11906" was wrong for this ascent: the apoapsis was at 11946.
2. **The node's delta-v is too large by 217 m/s, and its cause is not found.** On the live orbit at the node (sma 444,947 m, e 0.52829,
   apoapsis 680,020 m), the stand-in's speed at the node is 1565.4 m/s, and the circularisation on this orbit is 713.5 m/s. MechJeb's node is
   931 m/s (runs 3 to 8: 930.0 to 931.2 m/s).
3. **The circularisation itself is right.** `OrbitalManeuverCalculator.DeltaVToCircularize` on the live state gives 713.50 m/s (test
   `MechJebNodeLiveOrbitTests`, which is the same as vis-viva).
4. **The node's source is `DriveCircularizationBurn`.** An IL call scan (`MechJebAscentNodeCallsTests`) shows
   `MechJebModuleAscentBaseAutopilot.DriveCircularizationBurn` calls `OrbitExtensions.NextApoapsisTime`, `DeltaVToChangeInclination`,
   `DeltaVToCircularize` and `VesselExtensions.PlaceManeuverNode`. The node does not come from `DeltaVToChangeApoapsis` or `ChangePeriapsis`.

## Refuted hypotheses

- **A planning orbit different from the live one.** The node's patch orbit equals the live orbit from node creation (UT 11876) to ignition
  (sma 444,997 m, e 0.52815, run 5). Energy is constant while coasting; thrust is 0 from UT 11806 to 11933. So no energy is added between the
  node and the burn.
- **The rotating frame.** Earth's spin at this radius is 2.9157e-4 rad/s times 680 km, which is at most 198 m/s. The speed relative to the
  rotating body, |v - w x r| with spin axes X, Y and Z, gives 1568.7, 1763.5 and 1574.2 m/s (run 4). The gap is 217 m/s, which is more than the
  rotation can give.
- **The node UT.** The node at UT 11946 matches the apoapsis: the stand-in's timeToAp is 70.1 s, and the sim's altitude samples peak at about
  UT 11946 to 11951 (run 1: alt 80016 at 11945, 80039 at 11951).
- **The ascent's inclination target.** MechJeb's `MechJebModuleAscentSettings.DesiredInclination` is 0 (EditableDouble, run 8). The live
  orbit's inclination is 0.0677 degrees (the stand-in returns degrees: `UpdateFromStateVectors` multiplies by 180/pi). The inclination change to
  0 is 0.52 m/s on the live state. So the 597 m/s that the 931 m/s node needs as an inclination term (sqrt(931^2 - 714^2)) is not in the
  inclination change for this orbit.
- **Units.** The stand-in's `inclination`, `LAN` and `argumentOfPeriapsis` are degrees, and its positions and speeds are the same inertial
  frame that `DeltaVToCircularize` reads.

## Open

- The 931 m/s comes from a call in `DriveCircularizationBurn` that is not reproduced by calling `DeltaVToCircularize` or
  `DeltaVToChangeInclination` on the live orbit at the node UT. The in-flight call must see a different orbit or UT, or a different argument.
  Next step: decode the IL argument loads before each call in `DriveCircularizationBurn` (the `ldloc`/`ldfld`/`call` sequence, with
  `System.Reflection.Metadata`), then run that exact call on the live state in `MechJebNodeLiveOrbitTests`.
- Whether the sim's own inclination (the HUD's) agrees with the stand-in's (0.0677 degrees).

## Probes committed (diagnostics, behind the harness scenario)

- `godot/Scripts/Harness/Editor/EditorCheck.AutopilotAscent.cs`: `-ascent-until <UT>` ends the ascent scenario at a flight UT; `[node-trace]`
  every 0.25 s of flight from UT 11800 to 12000 (throttle, thrust, warp, remaining burn, MechJeb NodeExecutor and VesselState fields, the live
  orbit); `[node-timing]` once at the first node (orbit and node timing, the node's state, the rotating-frame speeds, the ascent settings'
  editable values, the classic ascent's fields, the vessel's latitude, longitude and heading fields).
- `modhost/Runtime/NativeModuleProvider.Autopilot.cs`: `DumpNodeTiming`, `DumpLiveOrbit`, `ReadEditableValue` (diagnostics only; no change to
  stand-in behaviour).
- `modhost/Tests/MechJebNodeLiveOrbitTests.cs`: the circularisation on the live node state (passes: 713.50 m/s = vis-viva), and the
  inclination change for the live state (prints; passes).
- `modhost/Tests/MechJebAscentNodeCallsTests.cs`: the call scan of the ascent and node classes (prints; passes). Run with
  `PERIAPSIS_MOD_CORPUS` set to the read-only install.

## Runs (all in C:/tmp, not in the repo)

| Run | PID | Purpose | Node UT | Node dv | Notes |
|---|---|---|---|---|---|
| 1 | 62476 | node trace to UT 12000 | 11946 | 931 | ascent ends ap 176.4 km, pe 79.9 km at UT 11959 |
| 2 | 63676 | node timing | 11946.02 | 931.07 | sma 444969, e 0.52823 |
| 3 | 58252 | node state | 11946.03 | 931.03 | speed 1565.27, visViva 1565.27, circularDv 713.63 |
| 4 | 54404 | rotating-frame speeds | 11945.99 | 931.15 | rotating-frame speeds 1568.7, 1763.5, 1574.2 |
| 5 | 53532 | live orbit and patch, to UT 11940 | 11946.15 | 930.92 | patch equals live, constant energy |
| 6 | 52676 | ascent settings and classic ascent fields | 11946.24 | 930.00 | desiredHeading 90.19 degrees |
| 7 | 54764 | editable values (lookup not yet correct) | 11946.11 | 931.01 | notfound |
| 8 | 32360 | editable values | 11946.22 | 930.98 | DesiredInclination 0, DesiredLan 0, DesiredOrbitAltitude 80000, DesiredApoapsis 0 |

## Tests

- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter` on `MechJebNodeLiveOrbitTests`, `MechJebAscentNodeCallsTests`,
  `MechJebCircularise1897Tests`, `ManeuverNodeRemainingBurnTests` with `PERIAPSIS_MOD_CORPUS=<corpus>`: 11 passed,
  0 failed.
- Godot head: `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Full quick tier and the ascent confirmation (ap and pe in 80 to 120 km) were not run: no fix exists to confirm. The last ascent (run 1) ends at
  ap 176.4 km, pe 79.9 km.

## Where the fault is

Not yet placed. The circularisation is correct in modhost and in MechJeb. The 931 m/s comes from `DriveCircularizationBurn`'s call path,
which the stand-in serves; the call is not yet reproduced. Core `sim/` is not implicated: its HUD apsides agree with the stand-in's.
