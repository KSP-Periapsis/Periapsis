# 1872: MechJeb ascent cutoff at circularisation (Kerbal X, native mod host)

Branch `1872-mechjeb-cutoff`, from `1870-mechjeb-orbit` (0a64ea6e). Not pushed, not merged.

## Goal

Plan 1870 left the ascent reaching a periapsis above 70 km at about 235 s, with the apoapsis then running away (97,000 km to 211,000 km, later NaN):
the engines were not cut at circularisation. Find why, measure the throttle MechJeb commands against the throttle the sim applies, log the part
names MechJeb's sim sees and fix the blank one, and check the stand-in orbit's elements near a circular orbit. Then one run to a closed orbit.

## Finding 1: the cutoff reads a node's remaining delta-v, which the stand-in never reduced

MechJeb's classic ascent (`MechJebModuleAscentClassicAutopilot.DriveCircularizationBurn`) places a circularisation node at the apoapsis
(`Vessel.PlaceManeuverNode`, which sets `ManeuverNode.DeltaV` and calls `UpdateFlightPlan`) and runs `Core.Node.ExecuteOneNode`. The node executor
(`MechJebModuleNodeExecutor.TickBurn`) takes the remaining delta-v each step as `node.GetBurnVector(Orbit).magnitude` (`UpdateDvLeft`), drives
`Core.Thrust.ThrustForDv(_dvLeft, ...)`, and ends the burn in `ShouldTerminateStock` when that remaining value is under 0.1 m/s (or stalls for a second
after progress), or when the node turns more than 90 degrees from the burn axis. The remaining value is the only cutoff: the executor does not
read the orbit's apsides or eccentricity for it.

The stand-in's `ManeuverNode.GetBurnVector` (`modhost/Stubs/Assembly-CSharp/World.cs`) returned the planned `DeltaV` converted to world axes at the
node's time. Nothing in the host or the stand-in ever changed `DeltaV` (grep: no writer outside the placement), so the remaining value stayed at the
planned 100-odd m/s for the whole burn. The 0.1 m/s test never passed, the stall test never saw progress, and the burn ended only when the node
turned 90 degrees away, which at this geometry took until the apoapsis had run to tens of thousands of kilometres.

The stock node's remaining burn falls as the vessel burns (MechJeb's own `DecrementDvLeft` comment says the stock node's delta-v updates; the Principia
path has to do it itself).

**Fix** (`World.cs`, `ManeuverNode.GetBurnVector`): at the first reading (or when `DeltaV` changes) the planned post-burn orbit is made from the
orbit's state at the node's time plus the planned burn. The remaining burn is that planned orbit's velocity less the current orbit's velocity, both
at the current state time (`orbit.epoch`), in the same `.xzy` axes as before. A burn that reaches the plan gives a remaining burn near zero; an
overshoot turns it round. (The first version compared at the node's time; see the run section for why that was not enough.)

## Finding 2: the throttle path is not the cause

The autopilot's throttle is set through `vessel.OnFlyByWire` (`NativeModuleProvider.Autopilot.cs`, `RunFlyByWire`). The result reaches the sim
through `DemoFreePlaySession.ApplyExternalAutopilot` only when it differs from the player's controls (`Differs`). That is correct for a commanded
0 when the player's throttle is also 0, and for any other value it overrides. The sim applies `_controls.Throttle` after the override through the
engine gate (`gateThrottle` in `StepPowered`). Nothing here stops a 0 from reaching the engines. The new fields below show it in the run.

## Finding 3: the stand-in orbit is right near circular (tests)

`Orbit.UpdateFromStateVectors` and the apsides (`ApR`, `PeR`, `ApA`, `PeA`) were checked by `StandInOrbitNearCircularTests` (new): a circular state at
80 km gives eccentricity below 1e-9 and apsides within 1 m; a near-circular state (e = 1e-6) gives its own elements within 0.5 m; a circular orbit
keeps its radius through a period within 1 m; the same object follows a kick and back, updated per state. The provider refreshes the orbit from the
sim's body-relative state every frame (`NativeModuleProvider.cs`, `UpdateFromStateVectors` with `BodyRelativePosition`/`BodyRelativeVelocity`). The
orbit's own elements were not the fault.

## Finding 4: the blank part name

The KeyNotFoundException `' (Part)'` is a part whose name is empty: `Object.ToString()` prints `name + " (Type)"`, so a blank name prints as
` (Part)`. Plan 1870 fixed the `ToString` stand-in; the blank name was still there. The sim gives each pose its part name from
`CraftAssemblyPart.PartName` (`DemoFreePlaySession.ExternalModules.cs`: `p.PartName ?? ""`), and a pose that reaches the host with no name becomes a
bare stand-in part (`NativeModuleProvider.CreateBarePart`, plan 1763) named "" in the vessel's parts list.

**Fix** (`NativeModuleProvider.cs`, `CreateBarePart`): a blank pose name takes `unnamed-<part id>`, so the stand-in's name is never empty.
**Diagnostic:** the ascent sample reports `parts=<n> blankParts=<k>` and logs the full part list once as `[part-names]` when a name is blank. The
run shows which part it is.

## Changes

- `modhost/Stubs/Assembly-CSharp/World.cs`: `ManeuverNode.GetBurnVector` returns the remaining burn (Finding 1).
- `modhost/Runtime/NativeModuleProvider.cs`: `CreateBarePart` never names a part "" (Finding 4).
- `modhost/Runtime/NativeModuleProvider.Autopilot.cs`: `AutopilotRequest` keeps the last fly-by-wire result per vessel, changed or not (diagnostic).
- `sim/World/ExternalModules.cs`: `IExternalModuleProvider.AutopilotRequest` (default null, diagnostic).
- `sim/Presentation/DemoFreePlaySession.ExternalAutopilot.cs`: `MechJebThrottle` (the commanded throttle, NaN when no callback), `AppliedThrottle`.
- `sim/Presentation/DemoFreePlaySession.cs`: `AppliedThrottle` is the engine gate's throttle in a powered step, 0 at the start of each step.
- `godot/Scripts/Harness/Editor/EditorCheck.AutopilotAscent.cs`: the ascent sample adds `mjThr`, `appThr`, `parts`, `blankParts`; `[part-names]` once.
- `modhost/Tests/StandInOrbitNearCircularTests.cs` (new): Finding 3.
- `modhost/Tests/ManeuverNodeRemainingBurnTests.cs` (new): the remaining burn falls with a burn, reaches zero at the plan, turns round on overshoot.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter` (orbit, node, object-name and stand-in orbit classes): 15 passed.
- Quick tier: see the commit report.

## Run

One run, the 1870 settings (`-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`, native host, the seven
named mods, `--max-fps 30`, `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, fresh saves). It ran to the 25-minute cap (exit 124) at t = 11999 (the
sample's last line), still in the burn. Numbers are the `[ascent-sample]` lines (`ap`, `pe` in metres, the HUD's values).

| t (UT) | Event | ap (m) | pe (m) | mjThr | appThr | thrust |
|---|---|---|---|---|---|---|
| 11812 | Coast, throttle falling | 77,013 | -360,011 | 0.85 | 0.86 | 1,285 kN |
| 11817 | Apoapsis reached 80 km, throttle off | 80,000 | -350,136 | 0.05 | 0.00 | 0 |
| 11830-11952 | Coast, apoapsis holds | 80,0xx | -349,6xx to -349,9xx | 0.00 | 0.00 | 0 |
| 11955 | Circularisation burn starts (about 2 s after the node's time) | 80,305 | -331,036 | 1.00 | 1.00 | 1,500 kN |
| 11963 | | 86,888 | -173,410 | 1.00 | 1.00 | |
| 11970 | Periapsis crosses 0 | 150,207 | 5,872 | 1.00 | 1.00 | |
| 11975 | | 400,672 | 48,157 | 1.00 | 1.00 | |
| 11983 | Apoapsis maximum in the run | 968,648 | 54,289 | 1.00 | 1.00 | |
| 11999 | Last sample (cap) | 708,122 | 28,238 | 1.00 | 1.00 | |

- **Throttle path (Finding 2) is correct:** `mjThr` (MechJeb's commanded throttle) equals `appThr` (the sim's applied gate throttle) at every
  sample, so the sim applies the command, including the 0 at apoapsis (t=11817 to 11952). The engines cut when MechJeb cut; the burn then
  stayed at 1.00 only from t=11955.
- **Mod exceptions:** `modExc=1` across the run (1870's flight check logged 62, and 5,900+ by the end). `blankParts=0` and `parts=70` in every
  sample; no `(Part)` KeyNotFound line and no `unnamed-` name appeared. The blank name did not occur in this run, so neither the 1870
  ToString fix nor the new fallback can be credited with the disappearance; the cause of the blank name is not identified.
- **Closed orbit: not reached.** Periapsis never reached 70 km (it crossed 0 at t=11970, peaked at 55 km at t=11982, then fell to 28 km at
  t=11999), and the apoapsis ran from 80 km to 968 km and back to 708 km. This run does not meet the target (periapsis above 70 km, apoapsis 80 to 120 km).
- **Discrepancy with 1870:** 1870 reported periapsis 70,108 m at t=11929. This run reads -350,022 m there. The two runs disagree at the same
  UT, and this one is the sample the run wrote; the 1870 figure is not reproduced.

**Why the first fix did not cut the burn (Finding 1, corrected).** The burn began at t=11955, two seconds after the node's time (about 11953).
The first fix compared the remaining burn at the node's time, against the orbit's velocity there, so the thrust applied after the node's time
never reduced it. The remaining burn therefore stayed near the plan for the whole burn, and the throttle stayed at 1.00. The fix below compares
the planned orbit with the current orbit now. Unit tests cover it (a node already in the past, burnt 50 m/s after a 2 s coast, reads 50 m/s);
**it has not been run in the game**.

## Not verified / open

- The run's numbers (below) are the only check of the cutoff in the real ascent.
- `' (Part)'` after the fix: see the run's `blankParts` and `[part-names]`.
- Mod exceptions (TweakScale, FAR, Kopernicus, the missing `PartDatabase.cfg`) are as in 1870, not touched here.
