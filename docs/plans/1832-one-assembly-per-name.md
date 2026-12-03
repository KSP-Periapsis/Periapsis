# Plan 1832: one assembly per name in the native host's DLL loading

Status: done on branch `1832-one-assembly-per-name` (from `1826-tweakscale-rescale`, 2a4e7789). Committed on the branch, not pushed, not merged.
Follows plan 1830, whose open question was whether the loader should refuse a second copy of the Scale library.

## Problem

`KSP-modtest` holds a loose `GameData/999_Scale_Redist.dll` beside TweakScale's `Scale.dll`. With both loaded by the native host, a slider change on
B9_Adapter_SM1 (value 2.5) threw `MissingMethodException: Method not found: 'TweakScale.ScalingFactor TweakScale.TweakScale.get_ScalingFactor()'`
in `TweakScale.PartDB.StandardPartScaler.ScalePartModelTransform`. The scale aborted: the part stayed at 1.25 and 0.031 t.

## Premise correction (what the two DLLs really are)

The request described the redist file and `Scale.dll` as two copies of one library with one assembly name. The metadata says otherwise:

| File | Assembly name | Assembly version | File version |
|---|---|---|---|
| `GameData/999_Scale_Redist.dll` | `Scale_Redist` | 1.0.0.0 | 2.4.8.9 |
| `GameData/TweakScale/Plugins/Scale.dll` | `Scale` | 2.4.8.9 | 2.4.8.9 |

They are different assemblies, so a rule that only compares DLLs of one assembly name never sees them. The duplicate is elsewhere: `Scale_Redist` is
also a **host stand-in** (`NativeModLoadContext.StandIns`, `modhost/Stubs/Scale_Redist`, plan 1648). Every reference to `Scale_Redist` binds to the
stand-in, and the loader still loaded the file as a mod DLL, because the file-name check (plan 1635) looks at `999_Scale_Redist`, not at the assembly
name. So two copies of the one assembly `Scale_Redist` existed in the process: the stand-in (the one the references bind to) and the file's copy.

## Fix

- **Stand-in by assembly name** (`modhost/Runtime/NativeModLoader.cs`, `NativeModLoader.Load`). A DLL whose assembly name is a stand-in name is not
  loaded; the stand-in answers that name. It is reported in `Failures` as `not loaded: the host's stand-in answers assembly Scale_Redist (one copy
  of each assembly name)`. The file-name check of plan 1635 is kept as it was.
- **Highest version among same-name file DLLs** (`SameNameDuplicates`, now over the pure `ChooseCopies`). For DLLs sharing an assembly name the one
  kept is the highest assembly version, then the highest file version (the version resource, `FileVersionInfo`, 0.0 when none), and a tie keeps the
  one listed first (the original's order). The others are reported with the kept one and the reason says the highest version is kept. Before, the
  first listed was kept regardless of version.

Why the stand-in wins over the file on a tie: the stand-in is the copy every reference already binds to. The file's copy would be a second assembly of
the same name, which is the failure. The stand-in's version (1.0.0.0) equals the file's, so the version rule alone would not decide it; the rule
"one copy per name, the host's when it holds one" does.

## Tests

`modhost/Tests/PluginDataDllsTests.cs` (the DLL scan's tests, plan 1806):

- `Of_copies_of_one_assembly_name_the_highest_assembly_version_is_kept`: older and newer, listed in both orders.
- `Ties_on_assembly_version_go_to_the_file_version_then_to_the_first_listed`: file version decides a tie; both equal keeps the first listed, in both orders.
- `A_DLL_named_like_a_host_stand_in_is_not_loaded_and_is_reported`: the host's own `0Harmony` stand-in file copied under the name `Renamed.dll`
  is not loaded (no assembly), and the failure names it.
- The existing same-name test (`A_second_DLL_of_an_assembly_name_already_listed_is_a_duplicate_of_the_first`) and the rest of the class are unchanged.

`dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter FullyQualifiedName~PluginDataDllsTests`: 13 passed, 0 failed.

## Verification (harness, before and after)

`editor-part-mods -mods-tweakscale`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_TWEAKSCALE_PART=B9_Adapter_SM1`, `PERIAPSIS_TWEAKSCALE_VALUE=2.5`,
`-install <modtest-install>`, `-mods` = the 53 entries of its GameData (51 non-stock folders plus the loose
`ModuleManager.4.2.3.dll` and `999_Scale_Redist.dll`), `--max-fps 30 --audio-driver Dummy --log-file`, fresh `-saves`, `-content-settings`, TEMP/TMP per run.
Godot: the console editor build (`godot.windows.editor.double.x86_64.llvm.mono.console.exe`). The run stops after the checkpoint (the launch stalls).

| Point | Before (1826 code, this worktree's base) | After (this plan) |
|---|---|---|
| Slider before | Scale: 1.25 | Scale: 1.25 |
| Slider after set 2.5 | Scale: 1.25 (value 1.25) | Scale: 2.5 (value 2.5) |
| Draft mass after (t) | 0.031 | 0.248 |
| Stand-in rescaleFactor after | 1.25 | 2.5 |
| Module currentScale after | 1.25 | 2.5 |
| Saved craft `currentScale` | 1.25 | 2.5 |
| Slider reloaded | Scale: 1.25 | Scale: 2.5 |
| Mass reloaded (t) | 0.031 | 0.248 |
| `get_ScalingFactor` MissingMethod in log | yes | none (0 lines) |
| Stand-in skip logged | no | `999_Scale_Redist.dll: not loaded: the host's stand-in answers assembly Scale_Redist` |
| `MissingMethodException` lines in log | 26 | 25 (the others are the unrelated Kopernicus, FAR and KSP-API misses, as before) |

Before: `harness-tweakscale-checkpoint.json` of the baseline run (`C:\tmp\p1832-out1`). After: `C:\tmp\p1832-out2`. Both are temporary and removed
with the worktree's temp folders at the end of the task. One run each; plan 1830 found three runs of one build agree to the digit.

## Warnings and checks

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after the change).
- `modhost` tests project build: no warnings.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set): three `Passed!` lines, 0 failed:
  Data 1335 of 1335, ModHost.Native 128 of 128, Sim 6188 of 6189 (1 skipped, not failed). 0 `warning CS` in the run's build output.

## Not done

- The highest-version rule is exercised by the test set's `KSPBurst` pair only, and that pair has equal versions (1.7.4.11), so the first-listed
  rule decided it, as before. No corpus DLL pair differs in assembly version. The file-version read uses the Windows version resource; not checked on
  macOS or Linux (it falls back to 0.0 there, so the tie then goes to the first listed).
- The stand-in's `ScalingFactor` is the host's own stub (plan 1648, `[H]` members). The rescale now runs against it; the real redist file's member
  list was not compared with the stub beyond the names the call sites use.
- The 1830 harness list with `ModuleManager.4.2.3.dll` and the other mods' behaviour are unchanged by this plan.
