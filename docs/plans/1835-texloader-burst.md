# 1835: KSPTextureLoader and KSPBurst stand-in gaps at startup

**Status:** on branch `1835-texloader-burst` (based on `1833-texloader-geometry`). Committed, not pushed, not merged.

Continues plan 1833 (`docs/plans/1833-texloader-geometry.md`), which left three open items: `KSPTextureLoader.Config.Load`,
`DX11.CacheCapabilities` (`SystemInfo.graphicsDeviceType`), and KSPBurst's `BurstCompile` plus the `StaticTypeReinitAttribute` type-load.

## Method

- Member references of each mod DLL were read with the committed `docs/analysis-tools/modsigs` tool (System.Reflection.Metadata, no
  decompilation). It showed the consumer side: `Unity.Collections.dll` (in the KSPBurst folder) names
  `Unity.Burst.BurstCompiler/StaticTypeReinitAttribute`, a nested type, so its reference resolves through the enclosing type, not a namespace.
  The stand-in had only a top-level copy.
- The loop was: run `-harness launch`, read the next `MissingMethod`/`MissingField`/`TypeLoad` line, check its stack for a frame in
  KSPTextureLoader or KSPBurst, add the member, rebuild, run again.

## Stand-in changes

- `Unity.Burst`:
  - `BurstCompiler` (static class): `IsEnabled` (false: callers take the managed path), `CompileFunctionPointer<T>`, `CompileILPPMethod2`,
    `GetILPPMethodFunctionPointer2` (returns `void*`, so the project allows unsafe code), and the nested `StaticTypeReinitAttribute(Type)`.
  - `FunctionPointer<T>`: `ctor(IntPtr)`, `Value`, `Invoke`.
  - `SharedStatic<T>`: `Data` (a `ref` to the value, held in a one-element array because a struct cannot return a reference to its own field)
    and `GetOrCreateUnsafe`; `Value` is now a property over `Data`.
  - `CompilerServices.AssumeRangeAttribute(long, long)`.
- `0Harmony`: `Harmony.UnpatchAll(string)` (instance; removes the records of one id, nothing was applied so nothing is restored).
- `Assembly-CSharp`: `ConfigNode.TryGetValue(string, ref ulong)`; `DebugScreenToggle` fields and `SetToggle(bool)`; `DebugScreen`,
  `DebugScreenSpawner` (static `Instance`, `debugScreens`, `screen`, `screenPrefab`).
- `UnityEngine.CoreModule`: `SystemInfo.graphicsDeviceType` (Direct3D 11 on Windows, Metal on macOS, Vulkan otherwise; the enum
  `UnityEngine.Rendering.GraphicsDeviceType` with its values marked [P]); `Texture.allowThreadedTextureCreation` (static);
  `QualitySettings.asyncUploadBufferSize` and `asyncUploadPersistentBuffer` (static, values kept, not applied).

## Iterations (`-harness launch`, native host, `-mod-log info`, all 58 GameData entries of the modtest install except Squad)

| run | mod exceptions (total) | missing-member lines from KSPTextureLoader or KSPBurst |
|---|---|---|
| 1 (baseline, before this plan) | **262** | `Burst StaticTypeReinitAttribute` (TypeLoad), `SystemInfo.get_graphicsDeviceType`, `ConfigNode.TryGetValue(String, UInt64&)`, `Harmony.UnpatchAll(String)` (raised from `KSPBurst.BurstCompile`) |
| 2 | 259 | `Texture.get_allowThreadedTextureCreation`, `QualitySettings.get_asyncUploadBufferSize` (both from KSPTextureLoader) |
| 3 | 258 | `QualitySettings.set_asyncUploadPersistentBuffer`: not reported (added before run 3); TypeLoad `KSP.UI.Screens.DebugToolbar.DebugScreenSpawner` from `KSPTextureLoader.UI.DebugUIManager.Initialize` |
| 4 (after this plan) | **256** | none |

The remaining missing-member and type-load lines (82 in run 4's log) are raised from Kopernicus, other mods and stock engine members
outside these two mods (`PQSCache.PresetList`, `AtmosphereFromGround.planet`, `PlanetariumCamera.GetCameraTransform`,
`GameSettings.TERRAIN_SHADER_QUALITY`, `MainMenu`, `FlightGlobals.GetBodyByName`). They belong to other plans.

Run 1 measured 262 here; plan 1833 recorded 263 for its own run on the same set. Both baselines are per-run measurements, not the same run.

## Tests

- `modhost/Tests/BurstStandInTests.cs`: the nested reinit attribute takes a `Type`; burst is not enabled and a `SharedStatic` keeps a
  value written through `Data`. The stand-in test classes (`BurstStandInTests`, `FarStandInTests`, `StandInApiTests`): 11 passed.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the reference install:
  ModHost.Native `Passed! 138`, Data `Passed! 1335`, Sim `Passed! 6188` (1 skipped). Three `Passed!` lines, none failing; 0 warnings.
- `dotnet build godot/Periapsis.Godot.csproj` and `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --no-incremental`: 0 warnings, 0 errors.

## Open

- Kopernicus and stock-engine gaps listed above (not in this plan).
- `KSPTextureLoader.Burst.dll` names `UnityEngine.CoreModule` types `Unity.Burst.BurstDiscardAttribute` and `Unity.Burst.LowLevel.BurstCompilerService`.
  Not missing in any run here (the loader's burst path did not run); not added.
