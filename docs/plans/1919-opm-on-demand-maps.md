# 1919: Outer Planets Mod's on-demand maps fail to load (and the texture stand-ins behind them)

**Status:** on branch `1919-opm-on-demand-maps` (from `origin/experimental-native-modssupport` at `bd3fd5f5`). Changes in `modhost/`, `data/Bundles/` (one helper) and one diagnostic hook. Committed on the branch, not pushed.

## 1. Question

Plan 1916 found no `[OD] ERROR: Failed to load map` line in a launch. Kopernicus's on-demand loader (`MapSODemand.Load`, through `KSPTextureLoader`) runs only when a body's maps are enabled: a PQS sphere of the body becoming active, or `OnDemandStorage.EnableBody`. This host runs no PQS sphere for a planet-pack body, so a launch never reaches the loader. The brief asked for the failure to be made to happen, the cause fixed, and 0 failures for all 24 maps with real sizes.

## 2. Making the failure happen (step 1)

**Probe.** `modhost/Runtime/KopernicusOnDemandProbe.cs`, called from `KopernicusBodyCount.OnLoaded`. When the environment variable `PERIAPSIS_MODHOST_ONDEMAND_BODIES` names a body (comma-separated), the probe calls the mod's own `Kopernicus.OnDemand.OnDemandStorage.EnableBody(string)` through reflection as that body finishes loading (the injector has registered the body's maps by then: `OnDemandStorage.AddMap` runs inside the body's load). Nothing in a player's game sets the variable.

Why the hook sits there: a first attempt (waiting for the maps to register from a frame loop, then enabling) saw no maps after 3,000 frames, because the injector finishes bodies only after the loop that waited. The body-loaded event is the point where the maps are known to exist.

Map registration was checked (`OnDemandStorage.Maps` count, 0 keys before the injector runs, the key is the body name): the `[OD] Adding for sphere <body> map named ...` lines come from `AddMap`.

**Harness run** (`-harness launch`, install `<modtest install>` read only, the 60-entry mod list of plan 1891, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` the same list, `PERIAPSIS_MODHOST_ONDEMAND_BODIES` = the 15 OPM bodies, `--max-fps 30 --audio-driver Dummy`, fresh `-saves` and `-content-settings` per run, `--log-file` in the run folder). The first failure, exact text (run H, the probe with no stand-in fixes):

```
[OD] ERROR: Failed to load map  at path OPM/OPM_Textures/PluginData/Nissee_height.dds
System.MissingMethodException: Method not found: 'Void* Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility.GetUnsafeBufferPointerWithoutChecks(Unity.Collections.NativeArray`1<!!0>)'.
   at KSPTextureLoader.Utils.LargeNativeArray`1.FromNativeArray(NativeArray`1 array)
   at KSPTextureLoader.CPUTexture2D.Create(TextureHandle`1 handle)
   at KSPTextureLoader.TextureLoader.DoLoadCPUTextureInner(...)
   at KSPTextureLoader.CPUTextureHandle.GetTexture()
   at Kopernicus.OnDemand.MapSODemand.Load()
   at Kopernicus.OnDemand.OnDemandStorage.EnableMapList(...)
   at Kopernicus.OnDemand.OnDemandStorage.EnableBody(String)
```

23 `[OD] ERROR` lines, one per map of the 23 registered maps whose body was named (see section 4 on the 24th). The brief for this plan quoted 21; this run gives 23. The 21 was not reproduced in any run, and the count depends on which bodies are named, not on a different cause.

## 3. Causes and fixes (step 2)

Each stand-in gap surfaced only after the one before it was fixed. The mod's IL (member references, `docs/analysis-tools/modsigs` and a throwaway opcode scan of the mod DLLs, no source read) named every member.

| # | Failure seen (run) | Cause | Fix |
|---|---|---|---|
| 1 | `MissingMethodException` `NativeArrayUnsafeUtility.GetUnsafeBufferPointerWithoutChecks` (H) | The stand-in has no buffer pointer | `NativeArray<T>.BufferPointer()`: a pointer-backed array returns its memory; a managed-backed one returns the address of its array, pinned for the array's life (`PinnedArrays`, a `ConditionalWeakTable` whose value frees the GC handle in a finalizer). `GetUnsafeBufferPointerWithoutChecks` and `GetUnsafePtr` return it. |
| 2 | `TypeLoadException` `UnsafeUtility` from scope `UnityEngine.CoreModule` (I) | No `UnsafeUtility` type in the engine stand-in | `UnsafeUtility` added (`SizeOf<T>`, `IsUnmanaged<T>` and `IsUnmanaged(Type)`, `MemCpy`, `MemClear`, `AlignOf<T>` (approximated by size), `AddressOf<T>`, `Malloc`/`Free` (native heap), `ReleaseGCObject` (no-op)). Signatures from the mod's member references. |
| 3 | `MissingMethodException` `UnsafeUtility.MemClear` (J) | Member not yet present | Covered by the set in row 2. |
| 4 | `data size did not match expected texture size (expected N, but got 0)` (K) | `Texture2D.GetRawTextureData<T>()` returned `default` (no data) | `GetRawTextureData<T>()` returns the texture's bytes as `T`. |
| 5 | Colour maps: `expected 1048576, but got 8388608` (L) | The mod expects a DXT colour map's base level in its own format (1 byte a pixel for DXT5, the 4x4 blocks as stored); the stand-in gave RGBA (4 bytes a pixel) | A DXT1 or DXT5 bundle texture keeps its base level as stored (`BundlePrefabs.BaseLevelBlocks`: the first `ceil(w/4)*ceil(h/4)*block` bytes; the mip chain after it is dropped). `Texture2D.PeriapsisStoredBytes`. |
| 6 | (M) storing the file bytes for every texture broke the height maps (`expected 2097152, but got 524288`) | Height maps are a single-channel format the mod reads as RGBA | Only DXT textures use the stored bytes; every other texture keeps its decoded pixels (as in L, where the height maps passed). |

The `BundleTextures.StoredBytes` helper (in `data/Bundles/BundleTextures.cs`) is the file-bytes read that `Decode` now shares; `Decode`'s output is unchanged.

## 4. Results (before and after)

Every run is `-harness launch` with the same arguments; the count is over the whole `godot.log`.

| run | state | `[OD] ERROR` | maps enabled | first exception |
|---|---|---|---|---|
| A | launch, no probe (the plan 1916 setup) | 0 (no map loads) | 0 | none |
| H | probe, no stand-in fixes | 23 | 23 | `MissingMethodException` `GetUnsafeBufferPointerWithoutChecks` |
| I | + row 1 | 23 | 23 | `TypeLoadException` `UnsafeUtility` |
| J | + row 2 | 23 | 23 | `MissingMethodException` `MemClear` |
| K | + row 2 (full set) | 23 | 23 | `data size did not match (expected 524288, but got 0)` |
| L | + row 4 | 12 (colour) | 23 | `data size did not match (expected 1048576, but got 8388608)` |
| M | stored bytes for every texture (row 6 tried) | 23 | 23 | `data size did not match` (height and colour) |
| N | row 5 (DXT only) | **0** | 23 | none |
| **O** | N + Eeloo's map in the list | **0** | **24 of 24** | none |

The 24 maps are the 24 `[OD] Adding for sphere` registrations: 11 bodies with two maps (colour and height), Hale with one, and Eeloo (stock) with one; the 15 OPM bodies named in the list cover 23 of them, Eeloo the other. Run O enabled all 24 (`[OD] ---> Map enabling self`: 24 lines).

**Exceptions in the final run (O) vs the baseline (A).** Baseline A: 8 `NullReferenceException` (TweakScale on `B9_Adapter_C125`), 32 `System.Exception` from `NativeModuleProvider.Emit` (the mods' own logged exceptions), 1 `IOException` (`Kopernicus.log` in use: plan 1895). Run O: the same 8, the same 32, plus one `Debug.LogException` wrapper around the same `IOException`. No exception site is new. `Error stripping shaders!` is 0 in both (plan 1916's shader strip is not on this branch's base; it is on its own branch).

**Sizes.** The mod's own check (`expected texture size`) passes for all 24 maps in run O. The harness does not read a map's width and height back, so "real sizes" is shown by that check, not by a size readout. [H: a direct readout is not captured.]

## 5. Test

`modhost/Tests/UnityCollectionsStandInTests.cs`, two new facts:
- `Buffer_pointer_of_a_managed_native_array_addresses_its_elements_and_the_copy_helpers_move_them`: the buffer pointer addresses element 2 of a managed array, `GetUnsafePtr` gives the same address, `MemCpy` and `MemClear` move and clear bytes, `SizeOf` and `IsUnmanaged` answer.
- `A_textures_raw_data_is_its_pixels_or_its_stored_base_level`: an RGBA32 texture's raw data is `w*h*4` bytes; a DXT5 texture with stored bytes gives them.

Targeted: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter FullyQualifiedName~UnityCollectionsStandInTests`: 10 passed, 0 failed.

## 6. Open

- The probe is a diagnostic. It stays in `modhost/` behind the environment variable; a harness scenario that sets it by flag would be cleaner [H].
- The colour-map rule (DXT base level as stored) is inferred from the mod's expected sizes for the OPM maps, not from the DDS headers. A map in another pack that is DXT but expects another layout would show as a `data size` failure, and the fix would be the same kind of rule.
- `AlignOf<T>` is approximated by size; `IsUnmanaged` for a struct is a field walk. Neither is hit by the OPM maps' types [H].
