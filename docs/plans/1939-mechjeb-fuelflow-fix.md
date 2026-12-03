# 1939: MechJeb FuelFlowSimulation max steps and the stage delta-V (findings, no code change)

Branch `1939-mechjeb-fuelflow-fix`, from `origin/experimental-native-modssupport` (1b1e5946). Committed locally, not pushed.

## Question

Plan 1936 left `FuelFlowSimulation.SimulateStage` hitting its 100-step limit, with the leading hypothesis [H] that the stand-in's
`Part.resourceRequestRemainingThreshold` (default 0) makes tiny remainders drain in tiny steps. This plan tests it, and checks MechJeb's per-stage
delta-V against our head's stage rows.

## Result of the one run (r0, head code unchanged)

Command: `editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, `Kerbal X.craft`, the 55-entry list of plan 1891,
`PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `PERIAPSIS_FAULT_SITES=1`, `--max-fps 30 --audio-driver Dummy`.

| Item | r0 |
|---|---|
| Exit | 1 (the ascent check failed; the godot process itself ended cleanly) |
| Orbit | apoapsis 80,084 m, periapsis 79,417 m: closed, above 70 km |
| `hit max steps` lines in `godot.log` | **0** |
| `modLoggedExceptions` / `modExceptions` | 0 / 2 |
| Digested NRE | `MechJebModuleCustomInfoWindow threw an exception in DrawGUI` (NullReferenceException, 2 lines) |

The check that failed is "the ascent raised no mod exception: 2 digested, 0 logged by a mod", and the 2 digested come from the custom-info window's
`DrawGUI`, not from the node executor named in the brief.

## What this shows

1. **The max-steps condition is intermittent.** Counts of `hit max steps` lines for the same craft and mod list: 20 (plan 1935 base), 16 (1935 head),
   16 (1936 r1), 8 (1936 r2), 0 (this r0). Every run of the same code gives a different count, so one run cannot test any change to the input values.
   The same trigger appears to be timing-dependent (the stage at which the sim runs against the live vessel), not only a stand-in value.
2. **The NRE site moved.** The node-executor NRE of 1936 r2 did not reappear in r0. The NRE that did appear is in `MechJebModuleCustomInfoWindow.DrawGUI`
   (MechJeb's window code, called every frame it is open). Not investigated further here.
3. **MechJeb's stage delta-V matches ours for the stage checked.** The harness report's `stageStats` (MechJeb's vacuum stats, `VacStats 2`) gives
   `DeltaV=2553.4` for `KSPStage=2`; our head's stage row `ours stage=2 ... dv=2553` agrees to 0.1 %. The engine stage `KSPStage=7` is
   `VacStats 7 DeltaV=3266.5` (atmosphere 2794.7), but our row for the crossfeed stage `stage=4` reads `dv=3035`. Our rows are numbered by staging
   index, not by MechJeb's `KSPStage`, so the mapping of stage 7 to our rows is not settled. This is the open part of the 10 % goal.
4. **Source of the threshold field, checked against the reference data.** `docs/analysis-tools/modil` on `MechJebLibBindings.dll`:
   `SimVesselBuilder.BuildPart` copies `Part.resourceRequestRemainingThreshold` straight into `SimPart.ResourceRequestRemainingThreshold`, and
   `SimPart.ResidualThreshold` = `SimResource.Residual * MaxAmount + that threshold`. On `MechJebLib.dll`, `ResourceMaxTime` skips resources with
   amount at or below the threshold, and `UpdateResourceDrainsAndResidualsInParts` compares amounts against it. The original's default value is not in
   any install data read here: a search of the install's `.cfg`/`.txt`/`.json` for the field name found nothing. The value therefore stays
   unknown ([H]); a value taken from MechJeb's IL would only be the threshold MechJeb compares with, not the field's default.
5. **Hypothesis not tested.** A value other than 0 needs several runs per value, because the count varies from 0 to 20 between identical runs. One run
   with 0 lines cannot show the change. This plan does not change the stand-in.

## Not done (the brief's list)

- No change to `modhost/Stubs/Assembly-CSharp/FlightComputers.cs` (the threshold stays at 0).
- No targeted test, and no quick-tier or warnings run: nothing in code changed. (`godot/Periapsis.Godot.csproj` built clean in this worktree, 0 warnings, before the run.)

## Next steps

- Repeat the ascent 3 to 5 times per threshold value (0 and a small value) to get the count's distribution, before any value is kept.
- Settle which of our stage rows is MechJeb's `KSPStage=7` (compare the crossfeed set of the radial boosters with `stage=4`).
- The `MechJebModuleCustomInfoWindow.DrawGUI` NRE: find the null in the stand-in's part or module that the window reads (fault site via
  `PERIAPSIS_FAULT_SITES=1`).
