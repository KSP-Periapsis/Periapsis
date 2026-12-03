# 1904: Kopernicus's fadeStart at Squad/Eeloo, and the blockers behind it (32 of 32 bodies load)

**Status:** on branch `1904-kopernicus-fadestart` (from `1903-kopernicus-injector`). Changes in `modhost/` only (stand-ins, not mod code). Builds with 0 warnings. Not pushed. **Solved for the count:** the host's count (plan 1903) reads 32 bodies loaded, 0 failed: the 17 stock bodies and the 15 OPM bodies. The next blockers are not body loads (section 4).

## 1. The lead was not the cause

Plan 1903 read `PQSLoader.set_FadeStart` as `this._transform.planetFade.fadeStart = op_Implicit(value)`. The lead's hypothesis was a null `value`, a `NumericParser<float>` the parser did not build. Read from the IL (scratch dumper, not kept), the parser cannot produce a null there:

- `Parser.ProcessValue(type, text)` returns `Activator.CreateInstance(type)` followed by `SetFromString(text)` for any `IParsable` type (`NumericParser<float>` is one). The parsed object is not null.
- `NumericParser<T>.op_Implicit(p)` is `p.Value`; `value` is never null on that path.

The null is `_transform`. `PQSLoader`'s constructor takes `_transform` from one of two places:

- a new body (no `pqsVersion`): `AddMod<PQSMod_CelestialBodyTransform>` on a new PQS, and sets `planetFade` on it;
- a stock body (`pqsVersion` present, Eeloo included): `_transform = GetMod<PQSMod_CelestialBodyTransform>(Value)`, and sets nothing else.

`Utility.GetMods(pqs)` returns `pqs.mods` whenever that array is not null, and only searches the children when it is null. The stand-in's `PQS.mods` is `new PQSMod[0]` (`Stubs/Assembly-CSharp/World.cs`), so the children are never searched and `GetMod` returns null. `planetFade` is then read through a null `_transform`. The earlier bodies never reached the setter because no stock PQS block sets `fadeStart` (the stock `System.cfg` PQS blocks are empty; OPM's `Eeloo.cfg` is the first that does).

Plan 1903 run 2 added a `PQSMod_CelestialBodyTransform` child to each PQS and got no change, which fits: the child is never searched.

## 2. Fixes

| change | file | what it fixes |
|---|---|---|
| each stand-in PQS lists a body-transform mod in `mods` (and `PQSModCBTransform`) | `modhost/Runtime/StockSystemPrefab.cs` (`PqsVersionOf`) | `_transform` non-null; Eeloo's `fadeStart` setter runs |
| `ScriptableObject.CreateInstance<T>()` takes the game's constraint (`where T : ScriptableObject`, no `new()`), built with `Activator` | `modhost/Stubs/UnityEngine.CoreModule/Rendering.cs` | Kopernicus's `MapSOParserBase<T>` JIT: "type argument 'T' violates the constraint" (a `VerificationException`) |
| `XKCDColors.ColorTranslator.FromHtml(string)` (nested, the name the mod references) | `modhost/Stubs/Assembly-CSharp/XKCDColors.cs` | Kopernicus's `ColorParser` `#` branch: "Method not found: ColorTranslator.FromHtml" |
| a body's `CelestialBody` is a child of its node (`SetParent(node.transform, false)`) | `modhost/Runtime/StockSystemPrefab.cs` (`Build`) | the template clone shared the template's body; Nissee and Thatmo are both `Template { name = Moho }`, and Nissee's `Body.Apply` (`CelestialBody.bodyName = name`) renamed Moho, so Thatmo's `Utility.FindBody("Moho")` failed |

A top-level `ColorTranslator` class was tried first (run 2) and removed: the mod references `XKCDColors/ColorTranslator` (a `TypeRef` nested in `XKCDColors`, read with the scratch dumper), so the top-level class was not the one it binds to.

Test changes: `StockSystemPrefabTests.Cloned_body_object_carries_a_body_node_with_the_same_body` asserted the copy shares the template's body; that is the Nissee/Thatmo fault, so the test now asserts a body of its own (renamed `..._with_a_body_of_its_own`).

## 3. Runs

Each run: `-harness launch` on `<modtest-install>` (read only), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` the 60-entry list of the brief, `-mod-log info`, `--max-fps 30 --audio-driver Dummy`, a fresh `-saves` per run, `--log-file` in the run folder, `godot/` built before each run (0 warnings, 0 errors).

Counts are the host's `Kopernicus body loaded (n)` lines (plan 1903) and the `Failed to load Body` lines. Stock 17, OPM 15.

| run | change in this plan | loaded (of 32) | failed | first failure |
|---|---|---|---|---|
| 1 | PQS lists its body-transform mod | 16 | 1 (Squad/Eeloo) | `ColorTranslator.FromHtml` not found (the fadeStart setter now passes) |
| 2 | a top-level `ColorTranslator` class (wrong type; removed in run 3) | 16 | 1 | same |
| 3 | nested `XKCDColors.ColorTranslator.FromHtml` | 16 | 1 (Squad/Eeloo) | `ScriptableObject.CreateInstance<T>` constraint, `MapSOParserBase` (VerificationException) |
| 4 | aborted: the `Rendering.cs` edit was not applied before the launch; stopped by its PID | n/a | n/a | n/a |
| 5 | `CreateInstance<T>` with the game's constraint | 18 | 1 (Thatmo) | `Unable to find: Moho` (`TemplateLoader.set_Name`, `FindBody`); Squad/Eeloo and OPM/Nissee load |
| 6 | the body is a child of its node | **32** | **0** | none (all 15 OPM bodies load after Nissee, list below) |

Run 6 list (in order): Sun, Moho, Eve, Gilly, Kerbin, Mun, Minmus, Duna, Ike, Dres, Jool, Laythe, Vall, Tylo, Bop, Pol, Eeloo, Nissee, Thatmo, Neidon, Plock, Sarnus, Urlum, Karen, Hale, Ovok, Slate, Tekto, Polta, Priax, Tal, Wal.

## 4. Left (not body loads)

- Kopernicus's on-demand map loads: 21 `[OD] ERROR: Failed to load map ... PluginData/<body>_color.dds` / `_height.dds` lines in run 6 (OPM's textures, each body's map). The bodies load; their maps do not. Next to look at: the stand-in's DDS / map reader path (`OnDemandStorage`).
- `[Kopernicus] Error stripping shaders!` x3 (run 6), logged after Kopernicus's `OnDemandStorage.DisableBody`.
- Plan 1903's known items unchanged: the `Kopernicus.log` file lock (plan 1895).

## 5. Build and tests

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (before every run).
- Targeted (`modhost/Tests`: `KopernicusStandInTests`, `KopernicusSunBodyTests`, `KopernicusBodyCount`, `StockSystemPrefab*`, `WrappedExceptions`): 90 passed, 0 failed. New tests in `KopernicusStandInTests`: the PQS mods list, the body of a node copy, `ColorTranslator.FromHtml`, `ScriptableObject.CreateInstance` with a map type.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = the reference install): ModHost native 285 passed, Data 1335 passed, Sim 6192 passed (1 skipped); 0 failed, 0 warnings.

## Outcome

- 32 of 32 bodies loaded, 0 failed (17 stock, 15 OPM), by the host count of plan 1903, run 6.
- The `fadeStart` cause: `_transform` null (`PQS.mods` empty in the stand-in, so `GetMod` found no body-transform mod), not the parsed value.
- Next blocker: the OPM on-demand map loads (`.dds`) and the shader strip, both logged, no body lost.
- Committed on `1904-kopernicus-fadestart`; not pushed.
