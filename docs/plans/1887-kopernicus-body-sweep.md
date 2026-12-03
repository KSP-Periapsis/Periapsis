# 1887: the Kopernicus body path swept offline (census), and the Sun's shader gap

**Status:** on branch `1887-kopernicus-body-sweep` (worktree `C:/tmp/p1887-kp`, base `1884-kopernicus-bodies`). Committed locally, not pushed, not merged. **The Sun still does not load.** Its load stops at the same material-loader gap as plan 1884, so bodies loaded is 0 and failed is 1 (the Sun).

## 1. The census sweep (offline, instead of one game run per gap)

The census (`ModLoadCensusTests`, `PERIAPSIS_CENSUS_OUT`, and a new test `Kopernicus_body_path_gaps_per_method`, `PERIAPSIS_BODY_GAPS_OUT`) lists each blocked method of `Kopernicus.dll` with its missing game-side members (`NativeLoadCensus.MethodGaps`). The sweep added the missing members in bulk, grouped by owning type.

Corpus: a private copy (`C:/tmp/p1887-corpus`) of Kopernicus, OPM, ModularFlightIntegrator, 000_Harmony, ModuleManager, plus DMagicOrbitalScience, NearFutureElectrical, NearFutureSolar and ContractConfigurator (the census asserts those four exist) and `sharedassets9.assets`.

| measure | before | after |
|---|---|---|
| `Kopernicus.dll` method bodies blocked by a missing member | 1819 of 9941 | 13 of 9941 |
| distinct missing members (census, all DLLs) | 1093 | 56 |
| methods the JIT compiles (census, all DLLs) | 20607 | 22405 |
| distinct missing keys in the Kopernicus gap list | 1044 | 14 |

The two failing census tests (`Census_sees_base_type_uses_and_the_static_flag`, `Kspcf_stand_in_gaps_ranked_per_method`) also fail on the base, because the subset corpus lacks B9PartSwitch and KSPCommunityFixes.

### What was added

- `modhost/Stubs/Assembly-CSharp/KopernicusBodyMembers.cs` and `KopernicusGenericMembers.cs`: partial declarations per owner, neutral bodies (`return default`), names and signatures as the census reads them. Nested owners and new types are included; types whose base class the IL does not show get no base (PQSMod_* get `PQSMod`, names used as components get `MonoBehaviour`).
- `modhost/Stubs/UnityEngine.CoreModule/KopernicusEngineMembers.cs`, `KopernicusGenericEngineMembers.cs`; `UnityEngine.ParticleSystemModule/KopernicusEngineMembers.cs`; `UnityEngine.PhysicsModule/KopernicusEngineMembers.cs`: the engine members the census lists (Light, Camera, Material, Texture2D, GameObject, Component, Object, the job runner and the generic GetComponent/Instantiate/raw-texture methods).
- About 130 existing stand-in declarations made `partial` (struct kind kept), so the generated parts can extend them.
- `PhysicsGlobals.RadiationFactor`, `SolarInsolationAtHome` and `GameUi.SolarLuminosityAtHome` gained no-op setters (the light shifter writes them). `PQS.Global_ScatterFactor` and `PQS.cacheRes` are now static, as the mod reads them.
- `ParticleSystem.MinMaxCurve` and `MinMaxGradient` are `partial struct` (the generator emitted classes).
- Two generator notes: the generator and its mark-partial helper are scratch tools and are not in the repo, since they are not needed again unless the census grows; `HeightAlpha` needed a parameterless constructor kept beside the census's two-argument one.

### Open on the body path (13 blocked methods, census still lists them)

These need a redesign, not an addition, because the stand-in already has a member of the same name with a different type or shape:

1. `ScaledSpaceFader.r` (`Kopernicus.Components.SharedScaledSpaceFader`): the stand-in has a property `r`; the mod reads a field.
2. `LibNoise.FastNoiseBasis` (`get_Seed`, `set_Seed`): the stand-in is an enum; the mod derives from it as a class (`NoiseLoader.Noise.FastNoise`, `FastBillow`, `FastRidgedMultifractal`).
3. `MapSO.GetPixelColor32(double,double)` and `(float,float)` return `UnityEngine.Color`; the stand-in returns `Color32` (`OnDemand.MapSODemand`).
4. `DDSHeaders.DDSHeader.dwCaps` and `DDSHeaderDX10.dxgiFormat` are `uint` in the stand-in; the mod wants the enums (`OnDemand.OnDemandStorage.LoadTexture`).
5. `MapView.max3DlineDrawDist` is static `float` in the stand-in; the mod reads an instance field (`RuntimeUtility.Force3DRendering`).
6. `AssemblyLoader.LoadedAssembyList.Contains(string)` (`Patches.PQS_ResetAndWait.Prepare`) is now added but is still reported; not verified why.

## 2. The Sun's material loader (open)

`Kopernicus.dll` reports `Could not determine which shader to load as `shader` was not specified in the material loader`. The only literal in the Kopernicus configs that names a shader is `EnforceShaders`/`EnforcedShaderLevel` (none names the Sun's shader). The stub side: `Shader.Find` returns a named stand-in (`Rendering.cs`), and `Material.shader` is null for a material created without a shader. Likely cause: the Sun's ScaledVersion material is a stand-in material with no shader, so its shader name is empty when the loader reads it. **Not confirmed** and **not fixed**; the next step is to log what the loader receives (the value of `material.shader` at the throw) in a harness run.

## 3. Harness (`-harness launch`, once)

- Install: `<modtest-install>` (read only); `-mods` = the 58 GameData folders (all except `Squad*`); `PERIAPSIS_MODHOST_NATIVE=1`; `-mod-log info`; fresh `-saves`; `--max-fps 30 --audio-driver Dummy`.
- Result: `Failed to load Body: Squad/Sun: Could not determine which shader ...`. **Bodies loaded: 0. Bodies failed: 1 (the Sun).** Stock and OPM bodies are not reached, because Kopernicus's injector stops at the first failed body.
- Altitude at the end: 3,822.7452 m (UT 11,703.3068 s, vertical 256.8239 m/s). This is not the ~4,029 m that plan 1884 recorded. The run was not repeated, so the cause of the 207 m difference is not known; it may be the harness's flight timing, not the body load. Plan 1884's figures came from a run with the older stand-ins.

## Tests and build

- Stub projects (`Assembly-CSharp`, `UnityEngine.CoreModule`, `UnityEngine.ParticleSystemModule`, `UnityEngine.PhysicsModule`) build with 0 errors.
- `godot/Periapsis.Godot.csproj`: 0 errors, 0 warnings.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set): see the Outcome.

## Outcome

See the Outcome section below, written after the quick-tier run.

## Outcome

Quick tier (PERIAPSIS_KSP_INSTALL set): Data 1335, ModHost native 276, Sim 6192 (1 skipped), 0 failed. Census: Kopernicus blocked methods 1819 -> 13; distinct missing members 1093 -> 56. Harness launch: 0 bodies loaded, Sun fails (shader not specified). Launch altitude 3,822.7 m vs 4,029 m before: the difference was environmental, not a code change (plan 1891 reran both commits with the same arguments: 4,029.3 m each).
