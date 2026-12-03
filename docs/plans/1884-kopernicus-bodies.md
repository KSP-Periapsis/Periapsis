# 1884: the Kopernicus star's start (regression), the sun's biome map, and the sun's next gap

**Status:** on branch `1884-kopernicus-bodies` (worktree `C:/tmp/p1884-kp`, base `1879-kopernicus-sun-body`). Committed locally, not pushed, not merged. **The Sun still does not load.** Its load now stops one gap further on, in the material loader. No other body was reached, so the bodies count is 0 loaded and 0 failed (see Open).

## 1. The regression: `KopernicusStar.Start` IndexOutOfRange

Measured in run 1 (the 1879 branch as it was): `System.IndexOutOfRangeException` from `Kopernicus.Components.KopernicusStar.Start()` in the harness log.

The IL of `KopernicusStar.Start` (operands only, dumped with a throwaway reader in the scratchpad) reads `this.sun.scaledBody` (the base class's `Sun.sun`), calls `GetComponentsInChildren<LightShifter>(true)` on that object, and takes element 0. An empty array gives the index error.

1875's spawn-time attach (`KopernicusStarLight.Attach`, from `SpawnPSystem`) gives the light shifter to the spawn's star body, `PSystemManager.Instance.systemPrefab.rootBody.celestialBody`. Run 2 measured the two bodies as the same object (`the spawn's star is the same body True`), so the body was not the cause. At `Start`, `Attach` found no light shifter under that body (it reported `light shifter attached now True` when called from the hook). So the spawn-time attach was not present when `Start` ran. **What removed it is not measured.** Candidates, none checked: the spawn attach returned early (the Kopernicus assemblies were not yet in `_loader.Assemblies`), or something after the spawn replaced the body's scaled-version children before `Start`. 1879 changed the spawn-time body nodes (`PSystemBody` as a component); the sun now loads further, so `Start` runs in a state 1875 never reached.

**Fix (measured):** `EngineRuntime.BeforeStart` (new static hook, called in `Send` before a `Start`), set by `NativeModuleProvider`'s constructor to `KopernicusStarLight.BeforeStart`. For a `Kopernicus.Components.KopernicusStar`, it attaches the light shifter under the body the star names (`Sun.sun`) right before its `Start`. `Attach` is idempotent, and the spawn-time attach stays. Run 2 onward: no IndexOutOfRange; the log reads `Kopernicus star 'Sun' before Start: light shifter attached now True`.

Tests: `modhost/Tests/KopernicusStarHookTests.cs` (4): attaches under the named body; idempotent; other behaviours untouched; no body does nothing. The stand-in types they use are in `modhost/Tests/KopernicusStarStandIns.cs` (`Kopernicus.Components.KopernicusStar`, `LightShifter`, carrying the mod's full names).

## 2. The sun's biome map: `Unity.Collections`

`KopernicusCBAttributeMapSO.CreateMap(MapDepth, Texture2D)` (measured from its IL, `docs/analysis-tools` modsigs and the scratchpad dumper): it sets `Attributes` and makes a `NativeArray<RGBA32>` (`ctor(int, Allocator, NativeArrayOptions)`, `set_Item`), then takes `fixed` pointers to the texture's `Color32[]` and the output `byte[]`, converts each with `NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<T>(void*, int, Allocator)`, schedules `ConvertFromTextureJob` through `IJobParallelForExtensions.Schedule`, calls `JobHandle.Complete()`, and only then releases the pins (`ldnull` to the pinned locals after the `Complete`, measured).

The job writes its output through the `NativeArray` that wraps the caller's pinned `byte[]`. A managed copy would lose that write, so the stand-in array reads and writes the pinned memory.

- `modhost/Stubs/UnityEngine.CoreModule/Jobs.cs`: `NativeArray<T>` gains a pointer-backed form (`FromPointer`), bounds-checked indexers (an `IndexOutOfRangeException` as an array gives), `ToArray`, `GetSubArray`, `CopyFrom`, `Dispose()`, `Dispose(JobHandle)`. `NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<T>`, `DeallocateOnJobCompletionAttribute`, `Unity.Jobs.IJobExtensions.Schedule<T>(this T, JobHandle) where T : IJob` (runs the job at once, as the indexed form does).
- `modhost/Stubs/UnityEngine.CoreModule/UnityEngine.CoreModule.csproj`: `AllowUnsafeBlocks` (the pointer form).
- `modhost/Stubs/UnityEngine.CoreModule/Rendering.cs`: `Texture2D(int, int, TextureFormat, int, bool)`; `AeroGeometry.cs`: `SystemInfo.SupportsTextureFormat` (true: the full-precision biome path [H]).
- `modhost/Stubs/UnityEngine.CoreModule/StockEngineTypesLoadable.cs`: `TextureCreationFlags`, `GraphicsFormatUtility.GetGraphicsFormat` (None [H]).
- Tests: `modhost/Tests/UnityCollectionsStandInTests.cs` (8): the type resolves under the engine assembly name the mod binds to; a write through a converted pointer reaches the pinned array; a read sees it; an index past its length throws; a managed array is zeroed and bounds-checked; `CopyFrom` between managed and pointer-backed; a scheduled single job runs and its native writes land; `Dispose` frees the managed array and leaves the caller's memory alone. The test project gets `AllowUnsafeBlocks`.

Measured: `Failed to load Body: Squad/Sun: Could not load type 'Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility'` (run 1) is gone. The next run's Sun failure moved to the body's load further on (section 3).

## 3. The sun's next gaps (one per run; each run is about 8 minutes)

| run | Sun's first failure | fix |
|---|---|---|
| 1 (1879 state) | `Could not load type NativeArrayUnsafeUtility` | section 2 |
| 2 | `Field not found: 'CBAttributeMapSO.nonExactThreshold'` | `nonExactThreshold` (float, zero [H]) on `CBAttributeMapSO` (`World.cs`) |
| 3 | `Field not found: 'ScaledSpaceFader.floatName'` | `ScaledSpaceFader` gets `celestialBody`, `fadeStart`, `fadeEnd`, `floatName`, static `faderMult`, static `GetAngularSize` (`World.cs`); `ScaledSpace.LocalToScaledSpace(ref Vector3d)` and `get_ScaleFactor()` (`Survey.cs`); `Sun.sunDirection`, `Sun.shadowBiasFlight` (`FlightComputers.cs`) |
| 4 | `Could not load type 'ScaledSun'` | `ScaledSun : MonoBehaviour` (`StockTypesLoadable.cs`) |
| 5 (final) | `Could not determine which shader to load as 'shader' was not specified in the material loader` | **open** |

Also in this plan, not on the run path yet: `MapSO`'s map methods are now `virtual` (`StockTypesLoadable.cs`). The census listed each one as "overrides ... not virtual in the stand-in": a call through the base type never reached the mod's override.

Altitude at the end of each launch: run 1 4,029.3126 m; runs 2 to 4 4,029.3074 m; run 5 4,029.3126 m. The Sun's failure is in the body loader, which runs in the host's own planet setup, and it did not move the sim's planet (the 0.005 m difference is the same one 1875 recorded between its base and final runs).

## 4. Bodies (item 3)

Not reached. The Sun is the first body; Kopernicus's injector stops at the first failed body (measured in 1879). No stock body and no OPM body was loaded in any run of this plan, so "Failed to load Body" lines for them are absent only because they were never tried. Count: 0 bodies loaded, 0 failed to load (the Sun is the one failure, in run 5).

The census (`ModLoadCensusTests` over `KSP-modtest`) lists about 3,140 distinct missing members and 3,165 uncompiled Kopernicus methods across all mods. Many of the Kopernicus gaps are on the body path: `ScaledSpaceFader.r` (a field the mods read; the stand-in has it as a property, so it cannot be added without a redesign), `PQSROCControl`, `CommNet.CommNetHome`, `UnityEngine.Rendering.ShaderPropertyType`, `TextureDimension`, `LightShadowResolution`, `LightShadowCasterMode`, `SpaceCenterFacility`, `PhysicsGlobals.SolarLuminosity` and `solarLuminosity`, `FlightGlobals.getUpAxis(CelestialBody, Vector3d)`, `ScaledSpace.get_ScaleFactor` (added), `DynamicAmbientLight`. A sweep of the body path's methods against the census is the next step.

## Tests

- `modhost/Tests/KopernicusStarHookTests.cs` (4, new), `modhost/Tests/KopernicusStarStandIns.cs` (test types), `modhost/Tests/UnityCollectionsStandInTests.cs` (8, new).
- Targeted run (`KopernicusStarHookTests`, `UnityCollectionsStandInTests`, `KopernicusStarStartupTests`, `KopernicusSunBodyTests`, `KopernicusStandInTests`): 81 pass, 0 fail.
- Godot head: `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (final build).

## Open

1. The Sun's material loader: `'shader' was not specified` (run 5). The material's shader comes from the Sun's template config; the stand-in renderer's material has no shader. Next gap.
2. The census sweep of the body path (section 4). Until the Sun loads, Kopernicus stops; OPM and the other stock bodies are not tried.
3. `ScaledSpaceFader.r` (field vs property, section 4).
4. The spawn-time light-shifter attach's loss is not measured (section 1); the pre-Start hook covers it.

## Outcome

Quick tier with `PERIAPSIS_KSP_INSTALL="<install>"` (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines, zero failures: ModHost native 276, Data 1335, Sim 6192 (1 skipped). Zero warning lines in the output. The Godot head builds with 0 warnings and 0 errors.

Harness (`-harness launch`, modtest install, the 60-entry mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`): altitude at the end 4,029.3126 m (runs 1 and 5) and 4,029.3074 m (runs 2 to 4). The regression is gone from run 2 onward. Bodies loaded: 0 (the stock and OPM set was not reached). "Failed to load Body" lines: 1 (the Sun, run 5).

The sun does not load yet: its load stops in the material loader (section 3, row 5). Item 3 of the task (every body loads) is not met.
