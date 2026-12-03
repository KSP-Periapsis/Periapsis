# 1903: the Kopernicus injector's count (16 of 17 stock bodies loaded), and the `fadeStart` setter that stops it at Squad/Eeloo

**Status:** on branch `1903-kopernicus-injector` (from `1899-kopernicus-geosphere`). Code change in `modhost/` only; builds with 0 warnings. Not pushed. **Not solved:** Kopernicus's injector still stops at the first failed body, `Squad/Eeloo`, on `Error setting 'fadeStart'`. The count is now measured (section 2), and the setter's failing field is narrowed (section 3), but the cause is not yet found.

## 1. What this plan adds

- **A host-side count of the bodies Kopernicus loads** (`modhost/Runtime/KopernicusBodyCount.cs`). Kopernicus logs its failures only. The host now subscribes, by reflection, to `Kopernicus.Events.OnBodyPostApply` (the body loader's `PostApply` event, one fire site [P]) and logs `[modhost-native] Kopernicus body loaded (n): <name>` for each body. The name is the body configuration node's `name` value. The event getter is a static method (`get_OnBodyPostApply`), and the event is null until the mod's own start has run, so the host subscribes before the instant addons, after them, and after the first loading frames (`NativeModuleProvider`). Test: `KopernicusBodyCountTests` (no install needed).
- **The IL offsets of the innermost exception** (`WrappedExceptions.Describe`): the frames of the `NullReferenceException` inside a setter's wrapper exception are printed too (before, only the wrapper's own frames were). Diagnostic only; no mod runs differently.

## 2. Numbers: bodies loaded by the injector

Denominator: the stock body catalogue (17 bodies, `Kopernicus/Config/System.cfg`) and OPM's 15 bodies (`OPM/KopernicusConfigs`), 32 in all (plan 1895's body list).

| measure | run 10 (this plan's last run) |
|---|---|
| stock bodies loaded by Kopernicus | **16 of 17**: Sun, Moho, Eve, Gilly, Kerbin, Mun, Minmus, Duna, Ike, Dres, Jool, Laythe, Vall, Tylo, Bop, Pol |
| stock bodies failed by Kopernicus | **1 of 17**: Squad/Eeloo (`fadeStart`, section 3) |
| stock bodies not reached | 0 (the injector stops at Eeloo, the last stock body in the system) |
| OPM bodies loaded / failed / not reached | **0 / 0 / 15**: the injector stops before them |
| all bodies (32) | 16 loaded, 1 failed, 15 not reached |

Target from the brief (every stock and OPM body loaded, 0 failed) is **not reached**.

## 3. Runs

Each run is `-harness launch` on the install `<modtest-install>` (read only), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` the 60-entry list of plan 1899, `--max-fps 30 --audio-driver Dummy`, a fresh `-saves` per run, `--log-file` in the run folder. Runs 6 to 10 add `-mod-log info` (the host's info lines are not written without it).

| run | change in this plan | injector's first failure | loaded / failed (stock 17) | note |
|---|---|---|---|---|
| 1 | none (1899 state) | Squad/Eeloo, `fadeStart` | not counted | reproduces 1899 run 7 |
| 2 | a `PQSMod_CelestialBodyTransform` child on each stand-in PQS, `PQSModCBTransform` set | Squad/Eeloo, `fadeStart` | not counted | no effect; reverted |
| 3 | run 1 + innermost-exception offsets (section 1) | Squad/Eeloo; NRE in `set_FadeStart` at IL 0x0001 | not counted | offset is the JIT's, not exact (section 4) |
| 4 | counter attached before the instant addons | Squad/Eeloo | 0 / 0 logged | counter got no events: the mod's event not set yet |
| 5 | same | Squad/Eeloo | 0 / 0 logged | same |
| 6 | `-mod-log info` | Squad/Eeloo | 0 / 0 logged | "not found": the event was read as a property (it is a getter method) |
| 7 | getter method | Squad/Eeloo | 0 / 0 logged | event object null at attach time |
| 8 | details of the miss | Squad/Eeloo | 0 / 0 logged | "event: null": the mod sets its events up later |
| 9 | attach retried after the instant addons and after the loading frames; `OnTemplateLoaderPostApply` | Squad/Eeloo | 17 template completions logged | a template completes before its body's child (PQS) runs, so Eeloo's template fired too: wrong event |
| 10 | `OnBodyPostApply`, body name from the body node | Squad/Eeloo | **16 / 1** | the list in section 2 |

## 4. The `fadeStart` failure (open)

The failing call (IL of the mod's assembly, read with a scratch reader, not kept):

- `PQSLoader.set_FadeStart(NumericParser<float> value)` is `this._transform.planetFade.fadeStart = op_Implicit(value)` (bytes: `nop; ldarg.0; ldfld _transform; ldfld planetFade; ldarg.1; call op_Implicit; stfld fadeStart; ret`). The runtime's IL offset (0x0001) is the JIT's nearest boundary and does not name the faulting instruction.
- `_transform` is written only in the two `PQSLoader` constructors (`GetMod<PQSMod_CelestialBodyTransform>` then `AddMod<PQSMod_CelestialBodyTransform>` on the loader's new `PQS`). Both constructors then set `_transform.planetFade = new AltitudeFade(...)`, unconditionally, and nothing else in `Kopernicus.dll` writes `planetFade`. So for a loader made by its constructor, `_transform` and `planetFade` are non-null. The static reading does not explain the NRE.
- `NumericParser<T>` implements `IParsable`, and the parser's value path (`ProcessValue`) returns the parsed value for it, so `value` is not null by that path either [P].
- **Why Eeloo is the first failure:** the stock `System.cfg` PQS blocks are empty, so no body before Eeloo sets a `fadeStart`. OPM's `OPM/KopernicusConfigs/SarnusMoons/Eeloo.cfg` does (`%Body[Eeloo] { %PQS { fadeStart = 105000 ... } }`), and the setter is reached for the first time there. So the fault is in the setter for every body that sets it, not specific to Eeloo. The earlier bodies pass only because they never call it.

The user's hypothesis (a null `planetFade` on the scaled body) is not confirmed: the static reading finds `planetFade` written only by the constructors, and the child-mod stand-in (run 2) did not change the error.

**Next step:** read the three values at the fault. A host-side Harmony prefix on `PQSLoader.set_FadeStart` (the mod's own `000_Harmony` is loaded) that logs whether `this`, `_transform`, `_transform.planetFade` and `value` are null, for Eeloo's loader. The run then says which one is null, and the fix follows. After it: the blockers behind it (the OPM bodies, 15 not reached).

## 5. Build and tests

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Targeted (`modhost/Tests`, `KopernicusBodyCountTests`, `WrappedExceptionsTests`, `KopernicusSunBodyTests`, `StockSystemPrefab*`, `KopernicusStandInTests`): 86 passed, 0 failed.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = the reference install): Data 1335 passed; ModHost native 281 passed; Sim 6192 passed, 1 skipped; 0 failed. Three `Passed!` lines, no warnings.

## 6. Left

- Section 4: the null at the `fadeStart` setter, and the Eeloo fix that follows from it.
- The 15 OPM bodies, not reached (their configs are after Eeloo's).
- The `Kopernicus.log` file lock (plan 1895): the Kopernicus logger's static constructor still throws, so Kopernicus's own warnings (the "non parsable type" line) never reach the log.

## Outcome

- Counted: 16 of 17 stock bodies loaded, 1 failed (Squad/Eeloo, `fadeStart`), 15 OPM bodies not reached (32 in all). Target (0 failed) not reached.
- Quick tier: Data 1335, ModHost native 281, Sim 6192 (1 skipped), 0 failed.
- Committed on `1903-kopernicus-injector`; not pushed.
