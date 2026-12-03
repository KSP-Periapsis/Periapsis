# 1936: mod-logged exceptions in the digest; MechJeb FuelFlowSimulation max steps (item 1 done, item 2 open)

Branch `1936-mechjeb-fuelflow-and-mod-logged-exceptions`, from `origin/experimental-native-modssupport`. Committed locally, not pushed.

## Item 1: the digest counts the exceptions a mod logs as text (done)

**Cause.** `NativeModuleProvider.Emit` groups an exception only when the line carries an `Exception` object or a caught trace ("\n   at "). MechJeb
logs its caught exceptions as plain text (`[MechJeb2] Exception in MechJebLib.FuelFlowSimulation.FuelFlowSimulation: System.AggregateException ...`),
so `modExceptions` read 0 while the log held 16 `hit max steps` lines (plan 1935).

**Change.**
- `modhost/Runtime/ModLoggedExceptionDigest.cs` (new): `TryClassify` recognises a line a mod logged as a caught exception: a capitalised
  `Exception in` at the start or after a `[tag]`, or `threw an exception`. It returns the mod (the leading tag, "" when none) and the message (the
  first line without the tag, cut to 200 characters). A lower-case "exception in" in prose is not one. `Add` counts it by mod and message.
- `modhost/Runtime/NativeModuleProvider.cs`: `Emit` feeds the new digest for every line not already digested (no `Exception` kind, no exception object,
  no caught trace), so no line is counted twice. `ExceptionReport` gains `modLoggedExceptions = { total, groups }`, with the groups as
  `x<count> [mod] <message>`. The existing `modExceptions` total, `digest` and `exceptionGroups` keep their meaning.
- `godot/Scripts/Harness/Editor/EditorCheck.FlightComputers.cs`: the "no mod exception" check requires both digests at 0; `modLoggedExceptions` is
  written to the report.
- `godot/Scripts/Harness/Editor/EditorCheck.AutopilotAscent.cs`: the ascent report gains `modLoggedExceptions` and `modLoggedGroups`, and a new
  check "the ascent raised no mod exception" requires both digests at 0 (it was not there before; the ascent had no exception check of its own).
- `modhost/Tests/ModLoggedExceptionDigestTests.cs` (new): 10 classifier cases (MechJeb's two shapes, a tagged and an untagged line, a trace line,
  a count notice, prose with "exception in", empty and null) and two digest cases (grouping by mod and message, long-message cut).

**Check.** `ModLoggedExceptionDigestTests`: 12 of 12 pass. Quick tier: Data 1335 passed, ModHost.Native 357 passed (7 skipped), Sim 6210 passed
(1 skipped), 0 failed. Harness run r2 (below) shows the new field working on a real ascent: the 4 MechJeb exceptions are counted in
`modLoggedExceptions` (`x4 [MechJeb2] [MechJeb2] Exception in MechJebLib.FuelFlowSimulation.FuelFlowSimulation: ... hit max steps of 100 steps`).

Note on the group text: MechJeb's line carries the tag twice (`[MechJeb2] [MechJeb2] Exception in ...`), so the group's message keeps the second tag.

## Item 2: MechJeb FuelFlowSimulation hits 100 steps (open, not fixed)

**Not fixed in this plan.** The brief's goal (0 max-steps lines, MechJeb's stage delta-V within 10 % of our head's) is not met. Findings:

1. **The loop.** `FuelFlowSimulation.SimulateStage` (MechJebLib IL, `docs/analysis-tools/modil`) runs at most 100 steps; each step applies a
   minimum time step (`MinimumTimeStep`, from `ResourceMaxTime` over the parts with drains) and exits only when `AllowedToStage` holds (no active engine
   left, or the next stage is reached). A stage that never reaches that state throws. The residual test uses `SimPart.ResidualThreshold` =
   `SimResource.ResidualThreshold` + `Part.resourceRequestRemainingThreshold`. Our stand-in (`modhost/Stubs/Assembly-CSharp/FlightComputers.cs`)
   gives that field the default 0. Whether the original's default is 0 could not be checked (no stock value in the install data read here), so this is
   [H]: a tank with a tiny remainder would drain in tiny steps and use up the 100.
2. **The stand-in data for one stage was measured, not yet compared.** The harness JSON already dumps every part at ascent start
   (`partsAtEngage`, `PartDumpLine`: stage, parent, crossfeed set, lookup targets, modules, resources with flow state, attach nodes, decouplers with
   stagingOn and inverseStage). For the Kerbal X it shows 73 parts; engines in stages 2, 7 with fuel from radial boosters in stages 3 to 6 through
   crossfeed sets. The craft file's `istg` values match the dump's `stage=` values for the parts checked (e.g. Rockomax32.BW istg 3, liquidEngine1-2
   istg 7, fuelTank istg 4 to 6). Not yet compared: each engine's propellant ratios and resource flow state against the part configs.
3. **Resource flow modes are not the gap.** `FlowModeOf` reads each resource's `RESOURCE_DEFINITION` (wired at `NativeWorld.cs:70`). Stock
   `Squad/Resources/ResourcesGeneric.cfg` has LiquidFuel and Oxidizer `STACK_PRIORITY_SEARCH` and ElectricCharge `STAGE_PRIORITY_FLOW`, which is what the
   stand-in reads from the database (the values the run used were not printed). (The stand-in's fallback for an unknown name is `ALL_VESSEL`.)
4. **Run-to-run variance.** Baseline r1 (current head, no changes): 16 max-steps lines, digested 0, the NRE absent. Run r2 (this branch): 8 max-steps
   lines (4 exceptions, two lines each), digested 2 (MechJebModuleNodeExecutor NullReferenceException, see below).
5. **A second MechJeb exception, not the max steps.** r2 logs 2 `MechJebModuleNodeExecutor threw an exception in OnFixedUpdate` lines
   (`NullReferenceException`), in `MuMech.MechJebModuleStageStats.RunSimulation`. r1 did not show it. Not investigated here.

**Next step (not done).** Log, from the stand-ins only, the resource amounts and flow state each engine's propellants draw from for the stage in
which the loop runs, and the residual values MechJeb's drain step sees (for example by a diagnostic on `Part.resourceRequestRemainingThreshold`
set to 0 and to a small value). Compare with the stock values, which must come from a reading of the install's data, not from decompiled source.

## Results

- r1 (baseline, head before this branch's code): exit 0, 16 `hit max steps` lines, apoapsis 80,100 m, periapsis 79,363 m, `modExceptions` 0.
- r2 (this branch): exit 1 (the new check fails, correctly: 2 digested, 4 logged), 8 `hit max steps` lines, apoapsis 80,107 m, periapsis 79,425 m. The
  ascent still reaches a closed orbit above 70 km.

## Verification

- `dotnet build modhost/Tests --no-incremental`, `modhost/Runtime --no-incremental`, `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings,
  0 errors.
- Quick tier with `PERIAPSIS_KSP_INSTALL` set to the workshop install: three `Passed!` lines, 0 failed.
- Licence headers on the two new files.
- Runs in `C:\tmp\p1936-runs` (r1, r2), deleted at the end.
