# 1992: modhost suite leak (DMagic seismic hammer after AlarmClock)

**Status:** not fixed. The pair `AlarmClockModTests` then `DMagicSeismicTests` still fails in the same way, and `DMagicSeismicTests` fails alone on this HEAD. The collection audit is applied. Branch `1992-modhost-suite-leak` from `origin/experimental-native-modssupport` (28ed7686, plan 1989), not pushed.

## Goal

Plan 1989 found that running an `AlarmClockModTests` runtime test before `DMagicSeismicTests` makes DMagic's seismic hammer throw a `NullReferenceException` in `DMSeismicHammer.Update` and miss its thump. Find the leaked state, reset it in the world, and make the pair pass in that order. Also put the native-world test classes into the `NativeWorld` collection.

## Finding 1: the premise "DMagicSeismicTests passes alone" does not hold here

With the alarm tests excluded (`--filter FullyQualifiedName~DMagicSeismicTests`, KSP-modtest as corpus and install), both DMagic tests fail on clean HEAD: 0 of 2 passed. The leak hypothesis cannot be tested against a passing baseline on this HEAD. The NRE and the miss are present in a fresh process.

## Finding 2: the NRE is a build-time log line, not a flight tick (option c)

The `NullReferenceException` is thrown in `DMagic.Part_Modules.DMSeismicHammer.Update`, with the top frame only (no deeper frame). A `Environment.StackTrace` captured at the first chance gives the host path:

```
DMagic.Part_Modules.DMSeismicHammer.Update()
NativeModuleProvider.UpdateModules(NativePartHost host)            NativeModuleProvider.cs ~856 (Start and Update of each module)
NativeModuleProvider.PartScale(...)  -> WithEditorPart(...)         ~556, ~886
CraftAssembly.Build -> CraftModuleMass.Bind -> ExternalModules.PartScale
DemoFreePlaySession.TryAddCraftFromFile / Create
FlightSessionBootstrap.CreateCore
DMagicSeismicTests.Fly
```

`UpdateModules` runs `Update` of a throwaway editor part to apply its saved size (plan 1761). That happens before the flight world's `DMSeismicHandler` (a `[KSPAddon]` whose `Start` sets `Instance`) exists, so `Instance` is null and the hammer's `getSeismicHammer` call throws. The NRE is caught by `Runtime.Guard` and logged. No flight frame throws it. **Decision (owner, option c): leave it alone.** It is a known harmless log line: one `[exception] NullReferenceException at DMagic.Part_Modules.DMSeismicHammer.Update` per `DMagicSeismicTests` world, from the throwaway part.

The pending-Start ordering the coordinator asked for already holds in `EngineRuntime.RunTick`: the Start loop runs over a snapshot of the behaviours before `FixedUpdate` and `Update`. No change was made there.

## Finding 3: the thump's ray (not fixed)

The thump's `CastAtGround` calls are the ones that decide "the ray did not reach our ground". Logged inputs for the pad craft (`The_seismic_hammer_alone`, KSP-modtest):

- Ground entry: vessel at the origin, loaded, `mainBody` set, `GroundBelowMetres` 0.569.
- `UpInVessel` (0.1, 1.0, 0.1) equals `vessel.transform.forward` (0, 1, 0.1): the stored up is the same plane as the transform's craft-Z. (A change to `transform.forward` was tried and gave the same result; it was reverted.)
- Cast 1 (`origin` (-1.0, -0.1, -0.4), `dir` (0, -1, -0.1)): hits, t 0.435 m. This is not the thump that gets filed.
- Cast 2 (`origin` (-0.9, -1.3, -0.5), `dir` (0.8, -0.5, 0.3)): misses. `dir · up` is -0.518 and the origin is 0.70 m below the ground plane, so the ground lies behind the ray (t < 0).

So the thump's origin is below the sim's lowest point of the craft. The sim's `GroundBelowMetres` is the clearance of the lowest contact box below the centre of mass (`ExternalGroundBelowOrigin`, DemoFreePlaySession.ExternalModules.cs 464), and the hammer's thump origin lies 1.3 m below the root, while the ground is 0.57 m below the root. Either the hammer's origin (DMagic's thumper offset from its part pose) or the craft's lowest point (which ignores the hammer's thumper) is inconsistent with the other. This is a geometry question between the sim's contact box and the mod's thump origin. It was not resolved; no fix was made.

## Finding 4: the leak itself is not isolated

Because the DMagic tests fail in a fresh process, there is no clean "alarm then DMagic" difference to isolate. The earlier probes (plan 1989 and this plan) found no leaked static in the NRE path: `DMSeismicHandler.Instance` is null only at the build-time call above, and `Time.timeScale` is 1.

## Collection audit (applied)

`[Collection("NativeWorld")]` added to the 20 modhost test classes that use stand-in statics, native host types or shared state: BurstStandInTests, EngineProbeTests, EveOverlayTests, GuiPressTests, InputMouseTests, KerbalStandInTests, KopernicusBodyCountTests, MessageCultureTests, MessageInvokerTests, ModLoggedExceptionDigestTests, ModelMeshReplacedTests, PlanetPackTests, PluginDataDllsTests, RenderObjectStandInTests, RenderReadCacheTests, RestrictedBinaryFormatTests, StockSystemPrefabTests, TransformCycleTests, TweakScaleSliderTests, UnityEngineForwardTests.

Left out (no shared state): MessageFlagsTests (no stand-in use), NativeVesselMotionTests (pure math; it reads `Planetarium.Zup` only).

`CorpusUnchangedTests` (CorpusGuard.cs) now carries the collection. Its first test reads the corpus, and the native-world tests are the only writers, so the collection keeps the two apart. Its second test is a negative control on a scratch tree and needs no collection, but it shares the class.

## Numbers

- Clean rebuild, `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` at HEAD: 0 warnings, 0 errors.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines, 0 failed. ModHost 414 passed, 7 skipped (of 421); Data 1347 of 1347; Sim 6216 passed, 1 skipped (of 6217).
- `DMagicSeismicTests` alone: 0 of 2 passed (both fail, `thump result: none`).
- Pair in order (`AlarmClockModTests`, `DMagicSeismicTests`, both filters, KSP-modtest): 6 total, 3 passed (the three alarm tests that run), 2 failed (both DMagic), 1 skipped (the disabler test, Skip-marked).

## Outcome

Not achieved: the pair and the DMagic class alone still fail. What was achieved: the NRE is identified as a known build-time log line from a throwaway part (not the leak); the thump's ray is traced to a 0.7 m origin-versus-ground inconsistency; and the collection audit is applied.

Remaining work for a later plan: decide whether the thump's origin or the craft's lowest point is wrong (a sim contact-box versus mod thumper geometry question), then rerun the pair and the class alone.
