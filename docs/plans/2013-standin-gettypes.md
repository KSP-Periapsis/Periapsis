# 2013 — Stand-in assemblies must survive GetTypes (ReadCommand)

**Status:** fix on the mod branch `2013-standin-gettypes` (worktree `C:\tmp\p2013-wt`), committed, not pushed. Branch base: `origin/experimental-native-modssupport` at 1042e6d8.

## Problem

Owner's log, build 1042e6d, native mod host on: KSPe's `Type.Find.ByQualifiedName` calls `Module.GetTypes()` on the loaded assemblies and gets
`ReflectionTypeLoadException` twice with
`Could not load type 'Unity.IO.LowLevel.Unsafe.ReadCommand' from assembly 'UnityEngine.CoreModule, Version=0.0.0.0'`.
That fails the type initialisers of `KSPe.IO.Hierarchy`1`, `Reflection.Version`1` and TweakScale's `TweakScale.GUI.Icons`, and TweakScaleCompanion's
startup.

## Cause

`ReadCommand` is an engine type (the asynchronous-read command) that the mod DLL `KSPTextureLoader.dll` binds to. The stand-in for
`UnityEngine.CoreModule` (`modhost/Stubs/UnityEngine.CoreModule/StockEngineTypesLoadable.cs`) had `ReadHandle` in `Unity.IO.LowLevel.Unsafe`
but not `ReadCommand`, so the name the mod's IL names did not resolve in the stand-in.

Evidence (IL metadata only, `docs/analysis-tools/modil --refs ReadCommand` on `GameData/KSPTextureLoader/Plugins/KSPTextureLoader.dll`):

- `KSPTextureLoader.FileLoader+<ReadFileContentsUnity>d__7::MoveNext`: `initobj`, `stfld` `Buffer`, `Offset`, `Size` on `Unity.IO.LowLevel.Unsafe.ReadCommand`;
- `KSPTextureLoader.Format.Bundle.VfsReader+<ReadAsync>d__2::MoveNext`: the same three fields;
- `KSPTextureLoader.Format.Bundle.VfsReader+<ReadRangesAsync>d__3::MoveNext`: `newobj NativeArray<ReadCommand>::.ctor`, `GetUnsafePtr<ReadCommand>`,
  `sizeof ReadCommand`, `stobj`, `Dispose`.

The reference is in method bodies and generic instantiations; it is not a field of a type (the state machines' hoisted fields are `ReadHandle`,
`LargeNativeArray` and similar, which resolve).

## Fix

Add the engine type to the core stand-in, next to `ReadHandle`:

```csharp
public unsafe struct ReadCommand { public void* Buffer; public long Offset; public long Size; }
```

Fields as the engine's public API has them (a buffer pointer, the file offset, the byte count). Nothing else changed in the stand-ins. The
other engine types KSPTextureLoader and the Unity.* mods name that the stand-ins do not model (`ReadStatus`, `JobRanges`, `JobType`,
`ScheduleMode`, `JobScheduleParameters`, and about 140 `UnityEngine` types in the census) are out of scope: they are missing references the census
already counts, and GetTypes passes over them.

## Tests

`modhost/Tests/StandInGetTypesTests.cs`:

- `Every_stand_in_assembly_lists_its_types_without_a_type_load_exception`: every stand-in (23 assemblies) through `GetTypes()` and the members
  (fields, methods, properties, constructors) of each type; zero `TypeLoadException`.
- `Every_loaded_mod_assembly_lists_its_types_without_a_type_load_exception` (`ModCorpusFact`, install-backed): the 60 mod folders and DLLs of
  `KSP-modtest` loaded through `NativeModLoader` (98 assemblies), plus the process's own assemblies; zero `TypeLoadException`.
- `ReadCommand_resolves_under_the_core_stand_in_with_its_three_fields`: the type resolves under `UnityEngine.CoreModule` with the three fields.
  Before the fix this test failed (`Type.GetType` returned null); after, it passes.

`modhost/Tests/KspeHierarchyTests.cs` `Case8_type_scan_and_version_generic_initialise_after_the_stand_in_fix` (`CorpusFact`): the TweakScale
load's type scan is clean and KSPe's generic `Version`1` runs its type initialiser (`RuntimeHelpers.RunClassConstructor`). Cases 1 to 7 still pass.

**Honest limit:** the in-process scan (`GetTypes` and member lookup over every loaded assembly, and over `AppDomain.CurrentDomain.GetAssemblies()`)
did not raise `TypeLoadException` before the fix either, in the test process or in the harness. The owner's failure is therefore evidenced by the
missing name (the test above), not by a before/after of the scan itself. The scan tests are regression guards for the stand-ins.

## Before / after

| Check | Before (1042e6d) | After (this branch) |
|---|---|---|
| `ReadCommand` resolves under `UnityEngine.CoreModule` | null (`ReadCommand_resolves...` fails) | resolves, three fields (passes) |
| Owner's log: KSPe `TypeInitializationException` / `ReadCommand` lines | present (owner's log) | 0 in the harness log below |
| Harness `-harness boot`, native host, full list, KSP-modtest, pre-fix stub build | passed, 0 `TypeInitializationException`, 0 `ReadCommand` | passed, 0 and 0 |
| Stand-in and mod-assembly `GetTypes` scans | pass | pass |

The harness does not reproduce the owner's start order (as plan 2011 also found), so its log checks are negative controls for this branch rather
than a reproduction.

## Harness log check

`-harness boot -pick-install <modded install>` with `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` set to the
standard list (plan 1966), `--audio-driver Dummy --max-fps 30 --log-file`, fresh temporary `-saves`, `-content-settings` and `-game-settings`
(run folder `C:\tmp\p2013-runs\boot-2`, deleted after the report). Result `passed: true`, exit 0. The log has no `TypeInitializationException`,
no `Could not load type`, no `ReflectionTypeLoadException`, and no `ReadCommand`. The one KSPe line left is the Versioning message of plan 2011
(KSPe catches it: "Cannot dynamically create an instance of type 'KSPe.Util.AddOnVersionChecker+Versioning'"), and TweakScale's report reads
"0 Show Stoppers found".

## Warnings and checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- `dotnet build sim/Periapsis.Sim.csproj --no-incremental`: 0 warnings, 0 errors.
- `dotnet build modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --no-incremental` (stand-ins included): 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, corpus variables set): Data 1377 passed, Sim 6211 passed,
  ModHost.Native 441 passed; 0 failed, 0 skipped.
- Targeted (`StandInGetTypesTests`, `KspeHierarchyTests`, `UnityCollectionsStandInTests`-free): 11 passed, 0 failed; the corpus tests ran against
  KSP-modtest (98 mod assemblies, 60 folders).
