# Plan 1920: Kopernicus Logger file lock

## Problem

A full-mods `-harness launch` sometimes logs `Kopernicus.Logger..cctor` `IOException` (file in use), seen in the digests of plans 1905, 1908, 1910 and 1913. Plan 1912 added a per-run overlay (`ModWriteOverlay`), but that overlay only takes writes when `PERIAPSIS_MOD_CORPUS` names the install.

## Findings (metadata only, no decompiled source)

- `modsigs` on `GameData/Kopernicus/Plugins/Kopernicus.dll` (the Logger type members, the user strings `Logs/`, `Logs/Kopernicus`, `.log`, and the member references `KSPUtil.get_ApplicationRootPath`, `Directory.Delete(String, Boolean)`, `File.Move`): `Kopernicus.Logger.get_LogDirectory` is `KSPUtil.ApplicationRootPath` + `Logs/Kopernicus`. The static constructor clears that folder before it opens `Kopernicus.log`.
- `ApplicationRootPath` is the stub in `modhost/Stubs/Assembly-CSharp/Calendar.cs`: `ModWriteOverlay.ModsRootOr(GameHooks.InstallRoot)`. That returns the run's overlay only when `PERIAPSIS_MOD_CORPUS` equals the install. Otherwise it returns the install: the shared corpus `Logs` folder.
- Two runs on one install therefore clear and re-create the same `Logs/Kopernicus` folder. The second run's clear hits the first run's open log: the IOException.
- No double open within one run: a run's log has one `Logger "Kopernicus" was created` line (the static constructor runs once). `Kopernicus.Runtime` is a separate file opened 34 s later.
- The corpus install's `Logs/Kopernicus` and `GameData/Kopernicus/Cache/mesh.hash` were rewritten by other agents' harness runs during this work (plan 1919 runs L and M, started 22:49:54 and 22:57:50, on the same install without this fix). Those writes are not from this plan's runs.

## Fix

- `ModWriteOverlay.ProtectHarnessInstall(installRoot)` (`modhost/Stubs/Assembly-CSharp/ModWriteOverlay.cs`): when `PERIAPSIS_MOD_CORPUS` is unset, it names the harness install, so every mod write against it goes to the run's overlay. An already-set value is kept, and a blank install names nothing.
- `NativeModuleProvider.ProtectHarnessInstall` forwards to it (`modhost/Runtime/NativeModuleProvider.cs`).
- `godot/Scripts/Boot.cs` calls it when `harnessScenario is not null`, before `InstallIfEnabled`.
- The player's real install is unaffected: the call sits behind the harness scenario, and `IsProtected` is unchanged.

## Tests

- `modhost/Tests/ModWriteOverlayHarnessTests.cs` (2 tests, collection `NativeWorld`): the unset variable is set to the install and the install is protected; an existing variable is kept; a blank install names nothing. `dotnet test` filter `ModWriteOverlayHarnessTests`: 2 passed.

## Harness evidence

Launch: `<godot-build>\godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot --audio-driver Dummy --max-fps 30 --log-file <out>/godot.log -- -harness launch -install <install> -saves <run>\saves -game-settings <run>\game-settings.cfg -content-settings <run>\content-settings.cfg -mods <58 folders of plan 1891> -out <run>\out`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` = the same list. `PERIAPSIS_MOD_CORPUS` was not set in the environment, so the new default is what ran.

| run | started | concurrent with | IOException lines in log | result |
|---|---|---|---|---|
| A | 22:47:24 | B | 0 | `harness-launch.json` written, altitude 4029.302 m |
| B | 22:47:24 | A | 0 | `harness-launch.json` written, altitude 4029.302 m |
| C | 22:53:03 | plan 1919 runs L and M | 0 | `harness-launch.json` written, altitude 4029.302 m |

Each run's Kopernicus logs (21 files) are in its own `saves-mod-overlay\Logs\Kopernicus`. The run log names the overlay paths and no corpus `Logs` path.

Corpus snapshot: no write from runs A, B or C can be shown from the timestamps alone. The corpus `Logs\Kopernicus` and `GameData\Kopernicus\Cache` changed at 22:51, 22:57 and 22:58, matching plan 1919's runs L and M (still running at the time). Run C's exit time is not recorded precisely. The A and B snapshots show no change before 22:51.

## Not done

- A baseline run without the fix was not made, so the IOException is not reproduced; the cause above is from the code and metadata.
- The three runs' JSON contents beyond the altitude figure were not compared with a baseline.
