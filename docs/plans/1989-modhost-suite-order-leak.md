# 1989: modhost suite order leak (polluter hunt)

**Status:** investigation only. The polluter is found to class level; the leaked state is not yet found and no fix is committed. Branch `1989-modhost-suite-order-leak` from `origin/experimental-native-modssupport`, not pushed.

## Goal

The full modhost suite (`PERIAPSIS_MOD_CORPUS` set, about 40 minutes) fails 27 of 576 tests, and most failing classes pass when run alone. Find the test class whose run leaves state behind for a later class, what that state is, and reset it in the `NativeWorld` constructor (mods' own statics stay).

## Method

Bisection by filter, not repeated full runs. Victim: a class that fails in a group and passes alone. Each step halves the group and keeps the victim. Filters are `FullyQualifiedName~Native.Tests.<Class>` joined by `|`, run with `dotnet test --no-build --environment PERIAPSIS_MOD_CORPUS=<corpus>`.

## Results

| Step | Classes run (with the victim) | Result |
|---|---|---|
| A | 40 collection classes, A to KpbsFromDll (includes the victim B9PartSwitchFromDllTests) | 20 failed of 207 |
| A1 | first 20 alphabetical, A to FarFlight | DMagicSeismicTests 2 failed of 59 |
| A1a | 10 classes, AlarmClock to ClampAndLinkedMeshStand, plus DMagicSeismic | 2 failed of 36 |
| A1a-i | first 6 of those, plus DMagicSeismic | 2 failed of 16 |
| A1a-ii | AlarmClock, B9Animation, B9PartSwitch, plus DMagicSeismic | 2 failed of 10 |
| pair | AlarmClockModTests, plus DMagicSeismic | 2 failed of 6 |
| pair | AlarmClockModTests.The_alarm_clock_runs_in_the_space_centre_and_its_window_opens, plus DMagicSeismic | 2 failed of 3 |
| pair | AlarmClockModTests.An_alarm_fires_on_time_under_warp_and_is_saved, plus DMagicSeismic | 2 failed of 3 |

Each AlarmClock test alone (with DMagicSeismic) is enough. DMagicSeismicTests passes alone (the victim in these tables is then the seismic class, not B9PartSwitch: the B9 failures came from later classes in the group).

Failure text in the DMagic victim: `DMSeismicHammer.Update` threw a `NullReferenceException`, and the thump's ray "did not reach our ground" (`Physics.PeriapsisGround` answered null). The hammer's score was 0 on the first run.

## Hypotheses tried and disproved

Each was a reset added to the `NativeWorld` constructor, then the pair `AlarmClockModTests.The_alarm_clock_runs_in_the_space_centre_and_its_window_opens` + `DMagicSeismicTests` was rerun. All still failed 2 of 3.

1. `Harmony.Records` (the static patch-record list in `modhost/Stubs/0Harmony/Harmony.cs`, never cleared). Cleared at world start: not the cause.
2. `GameEvents` subscriber lists (every `EventData<...>._handlers` static, never cleared). Cleared by reflection at world start: not the cause.

Checked and not the cause (by reading the code; not measured):

- `Physics.PeriapsisGround`, `_groundBelow`, `TerrainLayer` (set and read per provider).
- `GameHooks.Reset` already clears `WarpStopRequested`, `WarpRate`, `UniversalTime`, `PhysicsValue`, `ResourceNames`, `Model`.
- `ApplicationLauncher.ResetForHost` is already called in the stock reset path (`Science.cs`).
- `CanvasUiRecorder`, `GuiRecorder.Contributors` (static delegates, world-agnostic).
- `AlarmClockScenario`, `ScenarioRunner.PeriapsisLoaded` (reset per scene).

## Not yet checked (next steps)

- What `EnterScene(SpaceCentre)` and the alarm test leave that the seismic test reads: the space centre path sets `HighLogic`'s scene flags, adds scenario modules, runs `EnsureSpaceCentreBuildings`, `SupplyCareer` (funds and reputation), and starts the addons once (`_once`, kept across scenes by design).
- The mods the alarm test loads (`000_Harmony`, `000_ClickThroughBlocker`, `001_ToolbarControl`, `TriggerTech`) and their once-addons: a once addon outlives its world by design, so a world that does not reset it keeps its subscriptions and its `DontDestroyOnLoad` objects.
- `Time.timeScale` and `Physics`/`Time.fixedDeltaTime` written by the alarm tests' warp steps (the seismic test reads time).
- A probe inside the seismic `Update` (which member is null) would name the state directly, instead of more resets.

## Also noted

- Collection layout: 97 test classes carry `[Collection("NativeWorld")]`, which serialises them. About 27 test classes carry no collection and run in parallel with it (for example `RenderReadCacheTests`, `PluginDataDllsTests`, `GuiPressTests`, `EngineProbeTests`). Some of these touch the same statics, so the parallel run is a second, timing-dependent source of leaks. Not measured. Option: `[assembly: CollectionBehavior(DisableTestParallelization = true)]` in the test assembly, or move the non-collection classes that touch the runtime into the collection.

## Not done

- The full-suite before/after run (27 failed baseline): not run, because no fix was found.
- Build warning count: the trial builds of the modhost test project reported 0 warnings. The tree was reverted to the branch's source afterwards and not rebuilt, so the committed state's warning count is not measured here.
