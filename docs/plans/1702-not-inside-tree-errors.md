# Plan 1702: engine errors "!is_inside_tree()" from the launch clamp probe

**Branch:** `1702-not-inside-tree-errors`. **Status:** implemented, squash-merged into `main` (see the squash commit's title).

## Problem

Plan 1696 found `ERROR: Condition "!is_inside_tree()" is true. Returning: Transform3D()` in the `-harness physics-rate` log, from Godot's C# bridge, and did not find the source. The owner's question: where do they come from, do other scenarios show them, fix the cause (not by silencing it), and make a harness run fail or report them.

## Source

Found on `origin/main` (`a979dc22`). Four errors per process, each `get_global_transform (scene/3d/node_3d.cpp:649)`, with the C# backtrace:

`VesselNodes.FlattenTemplate` -> `VesselNodes.ProbeCaptures` (`VesselNodes.cs:2032`) -> `LaunchClampNodes.Capture` -> `MeasureMeshLength` (`LaunchClampNodes.cs:98` and `:102`) and `MeasureSectionPitch` (`:123` and `:126`).

`ProbeCaptures` builds a throwaway `holder` (a `Node3D` with the part template duplicated under it) to ask each capture class whether a part needs its nodes. The holder is never added to the scene tree. `LaunchClampNodes` read `_truss.GlobalTransform` and `mesh.GlobalTransform` there, which the engine answers with `Transform3D()` and an error. The measured values were wrong for that probe, but the probe's answer (is this a clamp) did not depend on them, so nothing visible broke. That is why it went unnoticed.

Scenarios that show the errors on `origin/main` (before the fix): `pad-idle`, `launch` (default craft), `map` (`-site orbit`) and `physics-rate` (`launch`, Kerbal X). All four show the same four errors: the probe runs once per part definition per process, and the stock launch clamp is probed in each.

## Fix

1. `LaunchClampNodes.InTrussSpace(node)`: the node's transform in the truss's space, multiplied from the local `Transform` of each node between the two. Inside the tree this equals `truss.GlobalTransform.AffineInverse() * node.GlobalTransform` (the parent chain of `Node3D`s); outside it reads no global state. Both measures use it. The clamp's numbers do not change: `harness-pad-idle.json` clamp block is identical before and after (`meshLengthMetres` 2.5346, `sectionPitchMetres` 2.5346, `trussScale` 1.0247).
2. The engine errors are counted: `LogRing` (already the engine logger, plan 641) counts every engine error (not a warning) by condition, function and place (`EngineErrorTotal`, `EngineErrorSummary`).
3. Every harness report carries `engineErrors` (`HarnessJson.AddRawKeys`, the same pass that writes `missingKeysOnScreen`), absent when none.
4. `-harness physics-rate` fails on any engine error since the process started (`PhysicsRateCheck.Finish`).

## Verification

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (before and after the fix).
- Before the fix (`origin/main`): `pad-idle`, `launch`, `map`, `physics-rate launch`: 4 engine errors each.
- After the fix: `physics-rate -rate-script launch -site orbit -craft "Kerbal X.craft" -rate-seconds 12`: passed, 0 engine errors, 0 rate changes, no `engineErrors` member. `pad-idle`: 0 errors, clamp block identical to the baseline. `launch` (default craft): 0 errors, same final readouts as the baseline. `map -site orbit`: 0 errors, the map JSON has no `engineErrors` member.
- Negative control: the old `LaunchClampNodes.cs` (from `origin/main`) with the new check: `physics-rate` FAILED with "4 engine error(s) logged, first: 4 x Condition "!is_inside_tree()" ...", exit 1. The fixed file was restored and rebuilt.

## Not verified

- Only the four scenarios above were run. Other scenarios (`tracking`, `hub`, the editor) were not run; the `engineErrors` member will show them if they log an error, but no sweep was done.
- The check counts the engine errors of a process; a harness run that uses `GD.PushError` for its own messages would count those too. None of the four scenarios did.
- The other capture classes (`PartPoseNodes`, `DeployNodes`, `ChuteNodes`, `PlumeNodes`) still read `GlobalTransform` in code that could run on a holder outside the tree. They did not log in these runs (the part kinds in those craft were not exercised by the probe); they were left alone as not seen.
