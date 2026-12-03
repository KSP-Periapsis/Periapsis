# 1879: the sun's body load ("Failed to load Body: Squad/Sun") and the wrapped exception

**Status:** on branch `1879-kopernicus-sun-body` (worktree `C:/tmp/p1879-kp`, base `1875-kopernicus-sunflare`). Not pushed, not merged. The Sun body still does not load: its load now stops one step further on, at the biome map (a `Unity.Collections` gap, known-bugs entry "Kopernicus: the sun's body load stops at its biome map (plan 1879)"). Part 1 (the host logs the cause) is done and tested. Part 2 found and fixed four stand-in gaps on the Sun's path; the fifth is open.

## 1. The host logs the wrapped exception's cause

Kopernicus's loader (`Kopernicus.Configuration.Loader`, measured from the IL operands) catches a body's exception, logs its message with `Logger.LogException` (its own log file, `Logs/Kopernicus/Kopernicus.log`), and throws `new Exception("Failed to load Body: " + name + ": " + ex.Message)` with **no** inner exception. `Injector.Awake` then calls `Debug.LogException` on that wrapper, so the host saw only the wrapper's message.

- `modhost/Stubs/UnityEngine.CoreModule/WrappedExceptions.cs` (new): a first-chance exception recorder (`AppDomain.FirstChanceException`, the last 32), installed by `EngineRuntime`'s constructor. `Describe(thrown)` finds the newest recorded exception whose message the wrapper's message ends with (`": " + message`) and returns its full text plus the IL offsets of its first four frames.
- `EngineRuntime.Write` appends that text to any logged exception that has no inner exception.
- Measured in run 3: the log now shows `System.NullReferenceException` with its frames and `IL 0x....` lines (the first diagnostic run that found the cause below).
- Tests: `modhost/Tests/WrappedExceptionsTests.cs` (4): the description names the first-chance exception; a wrapper with an inner exception gets nothing; an unrelated message gets nothing; a logged wrapper carries the cause into the engine log.

## 2. The stand-in gaps on the Sun's path

Measured per run (`-harness launch`, the modtest mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`), each run's first `Failed to load Body: Squad/Sun` line:

| run | Sun's first failure | cause (measured) | fix |
|---|---|---|---|
| 1 (before) | `NullReferenceException` in `TemplateLoader.Apply` (IL: `stfld PSystemBody::children` on a null copy, and `Component::get_gameObject` on a non-component) | `PSystemBody` was a **plain class** (`StockTypesLoadable.cs`, "not a component"). Kopernicus's IL does `GetComponent<PSystemBody>()` on a cloned body object and reads its `gameObject`. The original's `PSystemBody` is a component (also `docs/15` §"`PSystemBody` component ... the body's `GameObject`"). | `PSystemBody : MonoBehaviour`; every body node is a component on its own object (`StockSystemPrefab.BodyNode`); the default `PSystem.rootBody` too. |
| 2 | same NRE | (no change) | |
| 3 | `TypeLoadException: Could not load type 'PQSMod_CelestialBodyTransform'` in `TemplateLoader.PostApply` (IL 0; the whole method failed to JIT) | type missing from `Assembly-CSharp` stand-ins | `PQSMod_CelestialBodyTransform : PQSMod` with its corpus fields and `AltitudeFade` (`StockTypesLoadable.cs`) |
| 4 | `MissingFieldException: PQS.mapFilesize` | PQS members missing | `PQS` gets the corpus's fields (`World.cs`) |
| 4b (census after run 4, fixed before run 5) | `MissingFieldException`/`MissingMethodException` on the properties loader: `CelestialBody.progressTree`, `bodyDescription` and six more, `KSPAchievements.CelestialBodySubtree..ctor(CelestialBody)`, `MapSO.get_MapName()` | members missing | added (`StockTypesLoadable.cs`, `FlightState.cs`) |
| 6 | `CreateInstance<KopernicusCBAttributeMapSO>` violates the constraint | `CBAttributeMapSO` was a `UnityEngine.Object`, not a `ScriptableObject`; `GetAtt` not virtual | `CBAttributeMapSO : MapSO` (the original's base), `GetAtt` virtual, `MapAttribute.localizationTag` |
| 7 | `Utility.FindMapSO<T>` accepted; then `MapSO.get_BitsPerPixel()` not found | `MapSO` had no pixel surface | `MapSO` gets the corpus's members (empty map: lookups answer zero, `CreateMap` keeps nothing) |
| 8 (final) | `Could not load type 'Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility'` | `KopernicusCBAttributeMapSO.CreateMap` converts the biome map's data to a native array. No `Unity.Collections` stand-in exists. | **open** (known-bugs) |

The census (`ModLoadCensusTests`, `PERIAPSIS_CENSUS_OUT`) after run 5 lists no uncompiled `Configuration.Body`, `TemplateLoader` or `PropertiesLoader` method except the two that need `Unity.Collections`. It lists many other uncompiled Kopernicus methods (atmosphere, corona and city loaders, RnD, floating origin, the Burst PQS path); none were on the Sun's run.

**Regression to look at first (run 8):** the digest shows `1 x Kopernicus | KopernicusStar.Start | IndexOutOfRangeException` again. Plan 1875 fixed it (the light shifter attached under the star's scaled body in `SpawnPSystem`). Run 1 of this plan (before the stand-in changes) did not show it. The Sun's load now runs further, so the star's `Start` runs. Not investigated.

## 3. OPM and the other bodies

Not verified. Kopernicus's `Injector.Awake` loop stops at the first body that throws (the loader rethrows, measured), and the Sun is the first body, so no OPM body was loaded in any run of this plan. The absence of `Failed to load Body` lines for OPM is therefore not evidence that OPM loads. `Logs/Kopernicus/Kopernicus.log` in the modtest install (written by the run) lists only the Sun's failure.

## Tests

- `modhost/Tests/WrappedExceptionsTests.cs` (4, new).
- `modhost/Tests/KopernicusSunBodyTests.cs` (5, new): a clone of a body node reads back its body node; the terrain has the mod and material members; the body has the progress tree and adjective name; the body-transform mod has its fades; a progress tree is made for a body.
- `modhost/Tests/StockSystemPrefabTests.cs`: 2 new (a body node is a component on an object named after its body; a cloned body object carries a body node with the same body).
- Targeted run (`StockSystemPrefabTests`, `KopernicusStandInTests`, `KopernicusStarStartupTests`, `WrappedExceptionsTests`, `KopernicusSunBodyTests`, and the census test): 89 pass, 0 fail (the census test ran with `PERIAPSIS_MOD_CORPUS` once it passed).
- Quick tier: see the Outcome.

## Open

1. The Sun's biome map needs `Unity.Collections` (`NativeArrayUnsafeUtility`), which has no stand-in. Until it is there, Kopernicus stops at the Sun and no later body (OPM included) loads (known-bugs).
2. `KopernicusStar.Start` IndexOutOfRange is back in the digest (run 8). Investigate with the light shifter attach of plan 1875.
3. OPM bodies: unverified, see section 3.
4. The census test failed once with the corpus guard (plan 1659: `ModuleManager.ConfigCache` changed during its run, when the game ran against the same install). Not a stand-in problem; rerun when nothing else uses the install.

## Outcome

Quick tier with `PERIAPSIS_KSP_INSTALL` set to the reference install (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines, zero failures (ModHost native 264, Data 1335, Sim 6192 with 1 skipped), zero warning lines. The Godot head builds with 0 warnings and 0 errors. The Sun body is not loaded yet (section 2, row 8): the error moved from `NullReferenceException` in the template loader to `Unity.Collections`.
