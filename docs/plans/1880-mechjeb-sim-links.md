# 1880: MechJeb stage simulation links to parts outside the vessel

Branch `1880-mechjeb-sim-links`, from `1878-mod-integration-2` (c7d948a6). Not pushed, not merged.

## Goal

In `-harness launch` with all mods, MechJeb's `MechJebModuleCustomInfoWindow.DrawGUI` threw about 870 times through
`SimVesselBuilder.UpdateLinks` (plan 1878): `KeyNotFoundException` on a key printed as ` (Part)`. Also the harness report's
`modExceptions.total` (4) disagreed with the digest's groups (875). Find the link that points outside the vessel and fix the host;
find why the two counts differ and make them agree or name them clearly.

## Finding 1: the link is a part that left the vessel

MechJeb's `UpdateLinks` maps each part's `attachNodes[].attachedPart`, `srfAttachNode.attachedPart`, `parent` and `fuelLookupTargets` through a
dictionary built from the vessel's own parts. The host kept the neighbours' links to a part after that part left the vessel:

- `NativePartHost.Remove` (`modhost/Runtime/NativeWorld.cs`) took the part out of `vessel.parts` and destroyed its object, but did not touch the
  surviving parts' `attachNodes`, `srfAttachNode`, `parent`, `children` or `fuelLookupTargets`.
- `RemoveBareParts` (`modhost/Runtime/NativeModuleProvider.cs`) did the same for the plain stand-ins of a link change.

A destroyed part also compares unequal to itself (`Object.Equals` is `this == o`, and a destroyed object is `== null`), so a dictionary
lookup by it misses even when the key is the same object. Both cases reach MechJeb's `get_Item` as a `KeyNotFoundException`, every GUI pass.

**Fix** (`modhost/Runtime/PartLinkPruner.cs`, new): `PartLinkPruner.Prune(vesselParts)` clears every link of the vessel's live parts that names a
part not in the list (reference identity, a destroyed part is never live). Called from `NativePartHost.Remove` and once after `RemoveBareParts`
removed something. Links among the vessel's own parts are untouched. Cost: one walk of the vessel's links per removal, not per frame.

## Finding 2: the two counts measure different things

`ExceptionReport.total` summed `EngineRuntime.ExceptionCounts`, which counted only exceptions that reached `Write(LogKind.Exception, ...)`:
exceptions thrown into a message, a coroutine or a guard. The digest counted every logged line that carried an exception or a trace. Two
paths reached the digest without being counted:

1. A mod that catches its own exception and logs the text with its trace (MechJeb's `threw an exception in DrawGUI: ...` line, through
   `Debug.LogError`, `Write(LogKind.Error, string)`). This was the 869.
2. `Debug.LogException` (`Write(LogKind.Error, exception)`), the Kopernicus `PostApply` line (1).

Neither was counted, and neither was limited to `ExceptionLogLimit` (20 per key), so the 869 were all logged.

**Fix** (`modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`): both paths go through `CountAndLimit`, the same count and the same limit as a
thrown exception (`CaughtTraceKey` is `caught | <first line>`). **Fix** (`modhost/Runtime/NativeModuleProvider.cs`, `ExceptionReport`): the report
now carries `total` (every exception counted), `digestLogged` (lines that reached the log and the digest), `suppressed` (`total - digestLogged`,
the ones past the limit) and `digestSum` (the digest's group counts, equal to `digestLogged`).

## Counts

Harness: `-harness launch`, `PERIAPSIS_MODHOST_NATIVE=1`, `-install <modtest-install>`, the 60-entry mod list of plan 1878,
`-mod-log info`, `--max-fps 30 --audio-driver Dummy --resolution 1600x900`, fresh `-saves`, temp `TEMP`/`TMP` under `C:/tmp/p1880-*`. Exit 0 each run.

| Measure | Before (run 1, pre-fix; same config as plan 1878) | After (run 3, final) |
|---|---|---|
| `KeyNotFoundException` lines in `godot.log` | 869 | 0 |
| `threw an exception in DrawGUI` lines in `godot.log` | 869 | 0 |
| `modExceptions.total` | 4 | 5 |
| `modExceptions.digest` sum | 874 (803 + 66 + 5) | 5 |
| `digestLogged` / `suppressed` | not reported | 5 / 0 |
| Altitude at end (`altitudeEndMetres`) | 4029.3 m (plan 1878) | 4029.3 m |

Run 2 (pruner only, before the counting fix) had 0 KeyNotFound lines and 0 DrawGUI lines, `total` 4 and a digest sum of 5 (the Kopernicus
`Debug.LogException` line not counted), which is why run 3 was made. The `total` of 5 is the four TweakScale and Companion coroutine
`NullReferenceException`s plus the Kopernicus `PostApply` exception.

The digest's 869 MechJeb groups are gone because the host no longer throws them; the counting fix would have capped them at 20 had they still been thrown.

## Tests

- `modhost/Tests/PartLinkPrunerTests.cs` (new, 4): a link to a removed part is cleared (node, parent, child, lookup target: 4), a link within
  the vessel is kept; a destroyed part counts as outside the vessel even as the same object; a surface link to a part outside is cleared; a vessel
  with only its own links is unchanged.
- Build: `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Quick tier, `PERIAPSIS_KSP_INSTALL="<install>" dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`:
  - `Passed! - Failed: 0, Passed: 292, Skipped: 0, Total: 292` (Periapsis.ModHost.Native.Tests)
  - `Passed! - Failed: 0, Passed: 1335, Skipped: 0, Total: 1335` (Periapsis.Data.Tests)
  - `Passed! - Failed: 0, Passed: 6192, Skipped: 1, Total: 6193` (Periapsis.Sim.Tests)
  - No warning lines.

## Not done

- The pruner is covered by unit tests on the pure helper; `NativePartHost.Remove` and `RemoveBareParts` are exercised only through the harness run.
- Parts linked across two vessels are not pruned by a removal in the other vessel (a link between two craft is not a stack link by design).
- Not pushed. Not merged to `main`.
