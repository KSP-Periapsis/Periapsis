# 1850: what KER reads in flight for its fuel sources (continues 1825, 1827)

**Status:** fixed. The flight stand-ins now give KER the same fuel sources as the editor. KER's flight total for the Kerbal X on the pad is 4,400 m/s against the editor's 6,662 m/s. The whole difference is the pad's atmosphere: every flight stage equals the editor's stage once its Isp is put back to vacuum (the check below), so the flight number is the sea-level one, as the original game's flight engineer gives it.

## What KER reads (KerbalEngineer 1.1.9.5, the tag matching the installed 1.1.9.5 `KerbalEngineer.version`)

Source: `KerbalEngineer/VesselSimulator/PartSim.cs`, `Simulation.cs`, `EngineSim.cs`.

| Member | Where KER reads it | Editor | Flight, before 1850 | Flight, now |
|---|---|---|---|---|
| `fuelLookupTargets` | `SetupAttachNodes` builds `fuelTargets` from it; the walk `GetSourceSet_Internal` always follows `fuelTargets` | Each line lists its fed part; each fed part lists the line's parent (plan 1659) | Two-sided since 1827 (`LinkFuelLines`) | unchanged from 1827 |
| Fuel line parent (editor only) | `Simulation.PrepareSimulation`, `HighLogic.LoadedSceneIsEditor` only: `target.fuelTargets.Add(line.parent)` from `CModuleFuelLine.target` | Used | Not used by KER | Not used; the lookups above carry the same link |
| `attachNodes` (`attachedPart`, `nodeType`, `id`) | Walked only when the part has `fuelCrossFeed`, `nodeType == Stack`, and the node id does not contain `noCrossFeedNodeKey` | Stack links only; a surface child has **no** attach node on its parent | A surface child (radial tank, radial decoupler, winglet, clamp, leg, panel) was linked as a stack child (`Adopt`, `surface: false`), with stack nodes on both sides | A surface child is linked on `srfAttachNode` only (`AdoptFlightChild`) |
| `attachMode`, `srfAttachNode`, `attachRules.srfAttach`, `surfaceMountFuelTargets` | `SetupParent`: both parts' `fuelCrossFeed` and `srfAttach` mode | Surface link | Stack, so never a surface pair | Surface link, as the editor |
| `fuelCrossFeed` | The walk checks it on the part it stands on | Per craft (`xf`) | Equal | Equal |
| `inverseStage` | Tank priority (`GetResourcePriority`), engine stage (`bStage`), `DecoupledInStage` | Pod and heat shield -1 | Pod and heat shield 0 | Unchanged: neither holds fuel KER draws, and the per-stage numbers are equal with it |
| `decoupledInStage` / explosive node | `DecoupledInStage` follows `FindAttachNode(explosiveNodeID).attachedPart` | Equal | Equal (`fired=False` in both) | Equal |
| `crossfeedPartSet` | **Not read by KER** (no reference in the 1.1.9.5 source) | Whole vessel | Per crossfeed group (plan 1686) | Unchanged; KER does not use it, so it is not a cause (1827 suspected it) |
| `resources`, `flowState` | Amount and flow state per part | Equal | Equal | Equal |

Conclusion for the brief's list. `crossfeedPartSet` is not a KER input, so the flight groups do not change its numbers. `fuelLookupTargets` was the 1827 part, and it is right now. The stage-7 pool of 84 t came from surface children linked as stack children, not from the sets.

## Measured (`editor-part-mods -mods-flight-computers`, Kerbal X, `-install` KSP-modtest, 51 non-stock folders, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30`, `--audio-driver Dummy`)

Run folders: `C:/tmp/p1850-run1/out` (1827 fix only), `C:/tmp/p1850-run2/out` (1827 fix + surface links; the reported run). `kerStagesEditor` and `kerStagesFlight` (one second into the flight). KER's stage index 7 is the first burn; stage 2 the last.

**Editor against flight, now** (deltaV m/s, resource mass t, Isp s, thrust kN)

| KER stage | Editor dV | Editor Isp | Editor fuel | Flight dV | Flight Isp | Flight fuel | Flight thrust | Editor thrust |
|---|---|---|---|---|---|---|---|---|
| 7 | 302.0 | 314.5 | 12.0 | 258.9 | 269.6 | 12.0 | 2,391 | 2,790 |
| 6 | 351.5 | 313.6 | 12.0 | 306.0 | 273.0 | 12.0 | 2,054 | 2,360 |
| 5 | 420.2 | 312.2 | 12.0 | 374.0 | 277.8 | 12.0 | 1,718 | 1,930 |
| 4 | 3,035.2 | 310.0 | 48.0 | 2,794.3 | 285.4 | 48.0 | 1,381 | 1,500 |
| 2 | 2,553.4 | 350.0 | 8.0 | 666.8 | 91.4 | 8.0 | 65 | 250 |
| **Total** | **6,662.4** | | | **4,400.0** | | | | |

**Flight before 1850 (1827 fix only, `run1`)**: stage 7 2,797.6 m/s with 84.0 t; stages 6, 5, 4 no thrust, no dV (their engines were drained by the first burn); stage 2 666.8; total 3,464.4 (1827's 3,465).

**Pool per stage, before and after** (resource mass, t): before 84.0 / 39.1 / 33.6 / 28.0 / 8.0 (stages 7 to 4 and 2, stage 2 the same); after 12.0 / 12.0 / 12.0 / 48.0 / 8.0, equal to the editor.

### Sea level against vacuum

The flight stand-in gives KER the vessel's pressure (`staticPressurekPa` 100.15, 1 atm), so each engine's Isp is its atmosphere curve at 1 atm (for example `liquidEngine2-2_v2`: 350 at vacuum, 91.4 at 1 atm). The editor reads vacuum Isp. The per-stage dV is proportional to Isp at the same mass ratio, so each flight stage times (editor Isp / flight Isp) gives the editor's number:

| KER stage | Flight dV | Times editor Isp / flight Isp | Editor dV |
|---|---|---|---|
| 7 | 258.9 | x 1.1668 | 302.0 |
| 6 | 306.0 | x 1.1487 | 351.4 |
| 5 | 374.0 | x 1.1235 | 420.2 |
| 4 | 2,794.3 | x 1.0862 | 3,035.2 |
| 2 | 666.8 | x 3.8292 | 2,553.4 |
| **Sum** | 4,400.0 | | **6,662.2** (editor 6,662.4) |

So the flight total at vacuum is the editor's total to 0.01 %. The 34 % gap on the pad is the pad's sea-level Isp: stage 2 alone is 1,886 m/s of it (the vacuum engine at 1 atm).

## Fix

- `sim/World/ExternalModules.cs`: `ExternalPartRequest.SurfaceAttached` (the part sits on its parent's surface).
- `sim/Presentation/DemoFreePlaySession.ExternalModules.cs`: `IsSurfaceChild` (the part's only link to its parent is a surface link), set on each request.
- `modhost/Runtime/NativeModuleProvider.cs`: `LinkFlightPart` passes the child's `SurfaceAttached` to `Adopt`, which is now `AdoptFlightChild` (public, pure, testable): a surface child is linked on `srfAttachNode`, not on a stack node.
- 1827's fuel-line fix (`LinkFuelLineLookups`) is kept: the per-part `fuelLookupTargets` now equal the editor's (11 entries, index-shifted), checked by part in the dumps.

## Tests

- `modhost/Tests/FlightSurfaceLinkTests.cs`: a surface child is linked on its surface node and is not a stack neighbour on either side; a stack child is linked on stack nodes on both sides.
- `modhost/Tests/FuelLineLookupTests.cs` (1827): 3 of 3 still pass.
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` filtered to the fuel, surface, flight-computer and autopilot tests: 13 passed, 4 skipped (install-backed), 0 failed.
- The harness check `passed: false` in `-mods-flight-computers` is the pre-existing "no mod exception" line: 68 exceptions, from Kopernicus, FAR and TweakScale, none from KER (as in 1827).

## Open

- `IsSurfaceChild` is internal to the session, so it is covered by the harness numbers and by the modhost link test, not by its own unit test.
- The pod and heat shield `inverseStage` (-1 in the editor, 0 in flight) is left as it is: KER reads the stage of tanks, engines and decouplers, and the numbers agree without changing it.
