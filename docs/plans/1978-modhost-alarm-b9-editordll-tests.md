# 1978: modhost alarm-clock, B9 and editor-DLL test classes

**Status:** done for the four classes below; branch `1978-modhost-alarm-b9-editordll-tests`, from `origin/experimental-native-modssupport` (14b3959a). Not pushed.

## Goal

Plan 1969 grouped the 43 corpus failures; plan 1975 fixed the single-failure classes. This plan takes four more classes
(`AlarmClockModTests`, `B9PartSwitchFromDllTests`, `B9AnimationFromDllTests`, `EditorDllActionTests`), each run alone with
`PERIAPSIS_MOD_CORPUS=<corpus>` and `dotnet test modhost/Tests --filter "FullyQualifiedName~<Class>"`, twice. A class that passes alone is
order-dependent and left to plan 1973. Plan 1976 (the DMagic experiment path) and 1977 (ModSetRoundTrip's B9 subtype after resume), 1965
(MechJeb) and RasterPropMonitor are out of scope. Plan 1976 is not on this branch yet; nothing here touches its files.

## Results by class

| Class | Alone (before) | Alone (after) | Cause |
|---|---|---|---|
| AlarmClockModTests | 1 failed, 2 passed, 1 skipped | 3 passed, 1 skipped (x2) | **Lost wiring, ours.** `An_alarm_fires_on_time_under_warp_and_is_saved`: `the alarm's warp stop did not reach the session`. Plan 1653 (8e667647) made the session's `TakeWarpKillRequest` also drain the provider's `TakeWarpStopRequest` (a native mod's warp stop, e.g. KerbalAlarmClock's). Plan 1808 (4b5e7724) deleted `DemoFreePlaySession.Alarms.cs` and moved the method to `DemoFreePlaySession.Mods.cs` without that line. Restored. |
| B9PartSwitchFromDllTests | 3 failed of 3 | 3 passed (x2) | Three causes, see below. |
| B9AnimationFromDllTests | 1 failed of 1 (plan 1969 full run) | 1 passed (x2) | Plan 1795 (stand-in vessels): the test searched `world.Vessel.parts` only. Now `world.Vessels`. The before run was not repeated alone after the edit; the same pattern is confirmed by the Fuel-switch test below. |
| EditorDllActionTests | 3 failed in the plan 1969 full run; **passes alone** | 3 passed (x2), no code change | Order-dependent. Left to plan 1973. |

### B9PartSwitchFromDllTests (three causes)

1. `Fuel_switch_starts_and_switches_from_the_dll`: the craft's switcher part is on the stand-in vessel of the craft, not the active one
   (diagnosed: the vessels were `editor` (active, no parts) and `B9 Switch Test` (holds the part)). Plan 1795. The test now searches
   `world.Vessels`.
2. `Subtype_switch_in_the_editor_reaches_the_dll` and `...several_switchers_saves_each_once`: `ModuleB9PartSwitch.UpdateOnSwitch` threw a
   NullReferenceException inside the mod, during `PartWindowModel.ApplyEditor`. The stand-in's `EditorLogic.RootPart` was null there
   (`fetch` null, `CreatingParts` null): the test never built the editor's ship. The head supplies the craft to the provider on every change
   (`SupplyEditorCraft`), so the test now does the same with `ExternalEditorCraft.FromDraft`. The mod's own code is not changed.

### Changes

- `sim/Presentation/DemoFreePlaySession.Mods.cs`: `TakeWarpKillRequest` also returns true when `ExternalModules.Provider.TakeWarpStopRequest()`
  is true (the plan 1653 hook, restored). Effect outside tests: the head's warp goes back to 1x when a native mod stops the warp
  (`godot/Scripts/Boot.cs` reads `TakeWarpKillRequest` after each stepped frame). Before this, only the mods' own alarm kill reached the head.
- `modhost/Tests/B9PartSwitchFromDllTests.cs`: the flight test searches every stand-in vessel; the two editor tests supply the editor craft
  before the field set.
- `modhost/Tests/B9AnimationFromDllTests.cs`: the part is searched across `world.Vessels`.

## Checks

- Each class run alone, twice, with `PERIAPSIS_MOD_CORPUS` set (table above).
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1347 passed; ModHost.Native 403 passed (7 skipped);
  Sim 6216 passed (1 skipped). Three `Passed!` lines.
- The full modhost suite was not run (the orchestrator runs it on merge).

## Next steps

- Plan 1973: EditorDllActionTests and the other order-dependent classes (state carried between worlds in one process).
- Check the warp-stop path in the head (a native mod's warp stop from the hub or the space centre) once the next harness run is made; this
  plan verified it only in the modhost test.
