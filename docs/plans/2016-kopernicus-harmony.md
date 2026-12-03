# Plan 2016: Kopernicus under the native host: Harmony class processor, and what follows from it

Branch `2016-kopernicus-harmony` (from `origin/experimental-native-modssupport`). Mod branch only; not for `main`.

## Problem (owner's log, native host, full standard list, space centre)

1. `System.MissingMethodException: Method not found: 'HarmonyLib.PatchClassProcessor HarmonyLib.Harmony.CreateClassProcessor(System.Type)'`
   at `Kopernicus.Injector.ApplyHarmonyPatches` / `Injector.Awake`.
2. `TypeInitializationException: The type initializer for 'Kopernicus.Templates'` (13 times, inner `NullReferenceException`), then
   `muted: Kopernicus.RuntimeUtility.RuntimeUtility.LateUpdate threw in 10 consecutive frames`.
3. `[ShadowMan][Error] ShadowMan instance already existed?` and `NullReferenceException` in `Kopernicus.ShadowMan.Utils.FixSunsCoronaRenderQueue`.

## What was found

- **Which Harmony Kopernicus binds to.** The host's stand-in `0Harmony` (`modhost/Stubs/0Harmony`) answers every reference to the name
  `0Harmony`, and `NativeModLoader` never loads the install's real `000_Harmony/0Harmony.dll` (its simple name is a stand-in name, so
  it is skipped silently). A probe run (`PERIAPSIS_MOD_CORPUS` on `KSP-modtest`, Kopernicus booted with its injector) showed the stand-in
  recording Kopernicus's prefix and postfix patches (20 records) and no real `0Harmony` in the mod's load context. So the stand-in is
  the Harmony that Kopernicus gets.
- **The stand-in lacked the 2.x per-class API.** The real 2.2.1 library (modsigs on the install's `0Harmony.dll`) has
  `PatchClassProcessor CreateClassProcessor(Type)` and `List<MethodInfo> Patch()`. The stand-in had neither, so any mod that calls them
  fails with exactly the owner's message, at the first call.
- **Chain (inferred, not reproduced).** `Injector.Awake` calls the patcher before it copies the stock system prefab. An exception there leaves
  the prefab unbuilt, so `Kopernicus.Templates` (which reads the "Jool" prefab node) fails its static constructor, `RuntimeUtility.LateUpdate`
  throws each frame until muted, and with no Kopernicus star `ShadowMan`'s `FixSunsCoronaRenderQueue` dereferences a null
  (`KopernicusStarLight` / `GetBrightest`). This matches the owner's log order; it is not reproduced here (see below).
- **Not reproduced on `KSP-modtest`.** Its Kopernicus is 1.12.1-252. Its `Injector` has no `ApplyHarmonyPatches` and no reference to
  `CreateClassProcessor` (grep of every DLL in `GameData`). The owner's log names a method this install does not have, so the owner's
  Kopernicus build is a different one (newer). That is the one open question for the owner (see "Open").

## Fix

- `modhost/Stubs/0Harmony/Harmony.cs`: `Harmony.CreateClassProcessor(Type)` returns a new `PatchClassProcessor(instance, type)`.
  `PatchClassProcessor.Patch()` records that class's patch methods under the patcher's id through the same code `PatchAll(Assembly)` uses
  (split out as `RecordTypes(Type[])`, behaviour unchanged) and returns an empty list: nothing is applied, as before.
- `modhost/Tests/HarmonyClassProcessorTests.cs` (3 tests): the library signatures by reflection (`CreateClassProcessor(Type)` returns
  `PatchClassProcessor`; `Patch()` returns `List<MethodInfo>`); a fixture prefix class is recorded under its id with its target found, and
  `UnpatchAll` removes it; a null type records nothing and does not throw. The test file binds to `CreateClassProcessor` at compile time,
  so a missing or differently typed member fails the test build.
- Not added (scope): the rest of the 2.2.1 public surface the stand-in still lacks, e.g. `CreateProcessor(MethodBase)`, `Patch(MethodBase, ...)`,
  `Unpatch`, `GetPatchInfo`, `HarmonyMethod`, `AccessTools`, `CodeMatcher`. Kopernicus's own `Transpiler` methods already bind to
  `AccessTools`/`CodeMatcher` and never run (transpilers are recorded, not applied). A mod calling one of those would hit the same
  `MissingMethodException` class; each needs its own entry when it appears.

## Before and after (harness `-harness boot`, `KSP-modtest`, full standard list, `PERIAPSIS_MODHOST_NATIVE=1`)

Counts are lines in the run's `godot.log`. "Before" is the stand-in without the change (`b1`), "after" is with it (`b2`).

| Pattern | Before | After |
|---|---|---|
| `MissingMethodException` (any) | 0 | 0 |
| `CreateClassProcessor` | 0 | 0 |
| `TypeInitializationException` / `Kopernicus.Templates` | 0 | 0 |
| `threw in N consecutive frames` (muted) | 0 | 0 |
| `ShadowMan instance already existed` | 1 | 1 |
| `FixSunsCoronaRenderQueue` | 0 | 0 |
| `No main menu object` (Kopernicus) | 2 | 2 |
| `WARNING` lines in total | 71 | 71 |
| `Harmony` lines in total | 3 | 3 |

The boot passed in both runs (`harness-boot.json` `passed: true`). The owner's items 1, 2 and the NRE in item 3 do not reproduce on this
install, so the counts are 0 both times; the change removes the cause of item 1 for any Kopernicus that calls the class processor.

One run-to-run difference, not Harmony: KSPBurst's Burst step logs one different stand-in gap per run (`before`:
`Burst package not found: Method not found UniLinq.Enumerable.Reverse`; `after`: `Field not found: KSPAssemblyDependency.name`). Both are
KSPBurst reading a stock or UniLinq member the stand-ins lack; the order varies by run. Not touched here.

## Tests run

- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter FullyQualifiedName~HarmonyClassProcessorTests`: 3 passed.
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): `Periapsis.sln` gives Native 440 passed, 7 skipped; Data 1377 passed; Sim 6210 passed, 1 skipped; exit 0.
- Build: `godot/Periapsis.Godot.csproj` and the modhost test project, 0 warnings.

## Open

- **Owner to confirm the Kopernicus build.** Ask which Kopernicus version the owner's space-centre run used: the one with
  `Injector.ApplyHarmonyPatches` is not in `KSP-modtest` (1.12.1-252). A boot with that build's folder should show the owner's three
  classes before the fix and none after, if the chain above holds.
- Item 3's `FixSunsCoronaRenderQueue` NRE and "instance already existed" line are open (`docs/plans/known-bugs.md`). The NRE needs no
  `KopernicusStar` in the scene, which the injector chain above would give.
