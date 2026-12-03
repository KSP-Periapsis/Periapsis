# 1833: KSPTextureLoader's cctor (UnityEngine.Cubemap) and FAR's "DoRebuildMeshFlight" errors

**Status:** on branch `1833-texloader-geometry` (based on `1831-far-stress-init`). Committed, not pushed, not merged.

Continues plan 1831 (`docs/plans/1831-far-stress-init.md`), which listed both items as open.

## 1. KSPTextureLoader `TextureLoader` cctor: `UnityEngine.Cubemap` missing

Log (`godot.log`, the launch with every non-stock GameData entry): `System.TypeLoadException: Could not load type 'UnityEngine.Cubemap' from
assembly 'UnityEngine.CoreModule'` inside `KSPTextureLoader.TextureLoader..cctor()`. The cctor's member references, listed by the same token walk
the census uses (`NativeLoadCensus.MembersUsedWithOffsets`, run once as a probe, not kept): the texture kinds
`Texture`, `Texture2D`, `Texture2DArray`, `Texture3D`, `Cubemap`, `CubemapArray` (a `typeof` each), `Unity.Profiling.ProfilerMarker` (three
markers, present), and the collections the loader builds. Only the type had to exist: no cubemap is made in the cctor.

**Fix.** `modhost/Stubs/UnityEngine.CoreModule/StockEngineTypesLoadable.cs`: `UnityEngine.Cubemap : Texture` (a parameterless constructor and
`Cubemap(int size, TextureFormat format, bool mipChain)`, which sets the square size; no pixels) and `UnityEngine.CubemapArray : Texture`.
The cctor completes after this change: the `TextureLoader` exception group (10 per run) is gone.

**Test.** `modhost/Tests/FarStandInTests.cs`: `A_cubemap_stand_in_loads_and_keeps_its_square_size`.

**Next missing members, now visible (not in this plan's scope):** the loader's own methods run after the cctor, and they name members the stand-ins
lack, one run each: `KSPTextureLoader.Config.Load` (`MissingMethodException`, 1), `KSPTextureLoader.DX11.CacheCapabilities` naming
`UnityEngine.SystemInfo::get_graphicsDeviceType` (1), and `KSPBurst`'s `BurstCompile` (`MissingMethodException`, 1).

## 2. FAR's `GeometryPartModule.DoRebuildMeshFlight`: the coroutine label was wrong

The group the host printed as `coroutine FerramAerospaceResearch.FARPartGeometry.GeometryPartModule <DoRebuildMeshFlight>d__40` (21 + 8 + 5 + 5
+ 4) is not a coroutine error. Two facts, from the probes below:

- `EngineRuntime.Step` set `PeriapsisPhase` to the coroutine's name and never restored it. Every exception logged later, outside any coroutine
  (a part's `OnLoad` or `OnStart` while the part is built), was counted and printed with the last coroutine's name. After the fix the same
  exceptions are labelled `tick done` (the flight step that built the part), and the `DoRebuildMeshFlight` label no longer appears in the run.
- The full stack of the exception that the group reports was captured with a temporary probe on the first `NullReferenceException` whose
  top frame is `TweakScale.TweakScale.IsPartMatchesPrefab`: `at TweakScale.TweakScale.IsPartMatchesPrefab(ConfigNodeWithSteroids)`, called from
  `ExecuteMyUpgradePipeline(ConfigNode)`, called from `TweakScale.TweakScale.OnLoad(ConfigNode)`, called from `PartModule.Load` in the stand-in,
  from `NativePartHost.Create` (`NativeWorld.cs`, the module load loop). So it is a part-load exception of TweakScale's own module, not FAR's.
  The exception has no inner exception (a plain `NullReferenceException`).

**Fix (host logging).** `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`, `Step`: the phase is restored in its `finally` to the caller's
phase, as `NoteFailure` already does for messages. Totals do not change; the attribution does.

**Stand-in member at fault: not identified.** A probe listed the member references of the faulting method (with IL offsets) and of the
`UpgradePipelineStatus` constructor (`prefab` field). In `IsPartMatchesPrefab` the stand-in members before the faulting offset are
`PartModule.part`, `Part.partInfo`, `AvailablePart.partPrefab`, and `Part.Modules` (twice). A probe at the module load showed that for every
TweakScale module the `partInfo.partPrefab` is set and its `Modules` is non-null before `Load`, so none of those returns null there. The
faulting instruction (IL offset 33, between a constructor call and a field store) is likely inside a constructor that was inlined, which the
stack does not show. Not fixed here; the remaining 22 TweakScale `IsPartMatchesPrefab` exceptions stay in the log as "tick done".

The same run shows the other part-load null references, also unchanged here: `TweakScale.UpdateFirst` (75 + 4, near `get_IsScaled`),
`Restock.ModuleRestockLaunchClamp.LateUpdate` (30, near `LaunchClamp::initialHeight`), `Restock.ModuleRestockLinkedMesh.OnStart` (8),
`TweakScale.SetupPrefab` (5, near `Func<UrlDir+UrlConfig,bool>::.ctor`), and `Restock.ModuleRestockLaunchClamp.OnStart` (5).

## 3. Other missing engine types in the log

- `Exception while loading ... addons`: none in this run (the FAR loader completes, plan 1831).
- `TypeLoadException` naming a missing `UnityEngine` type: `UnityEngine.Cubemap` (2 lines), fixed above.
- `TypeLoadException` naming `StaticTypeReinitAttribute` (`Unity.Burst`, 1 line): the stand-in `Unity.Burst.StaticTypeReinitAttribute` exists
  (`modhost/Stubs/Unity.Burst/SharedStatic.cs`), but the consumer's type reference resolves with no namespace. Not a `UnityEngine` type, not
  changed here.

## Measurements

Harness `-harness launch`, native host (`PERIAPSIS_MODHOST_NATIVE=1`), `-mod-log info`, `--max-fps 30 --audio-driver Dummy`, install (a modtest
folder, not copied), `-mods` = every non-stock GameData entry (loose files and the ModuleManager cache folders included, as asked).
The count is the run's `modExceptions.total`.

| run | mod exceptions (total) | `TextureLoader` cctor | FAR coroutine label |
|---|---|---|---|
| before (branch base `023d1765`) | **271** | 10 | `coroutine ... DoRebuildMeshFlight`: 21 + 8 + 5 + 5 + 4 (stale label) |
| after (this plan) | **263** | 0 | none; the same exceptions read `tick done` |

Plan 1831 recorded 275 for its set (the 52 folders without the ModuleManager cache folders and without the loose files); this run's set
differs, so the two baselines are not the same measurement. The before and after runs here share the set.

## Tests

- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the reference install:
  Data `Passed! 1335`, ModHost.Native `Passed! 136`, Sim `Passed! 6188` (1 skipped). Three `Passed!` lines, none failing.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental` and `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --no-incremental`:
  0 warnings, 0 errors.

## Open

- TweakScale `IsPartMatchesPrefab` (22) and the other part-load null references listed in section 2.
- FAR's `FARVesselAero.FixedUpdate` (`HasModuleImplementingFast`, 1), `FARPartGeometry` `LoadGlobals` (`List` enumerator version, 1) and
  `ConfigAdapter.DoLoadConfig` (`AggregateException`, 1): real FAR coroutine errors, not traced here.
- `KSPTextureLoader.Config.Load`, `DX11.CacheCapabilities`, `KSPBurst.BurstCompile` (section 1).
