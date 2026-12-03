# 1961: the second MechJeb core on the Kerbal X ascent (origin found; NRE not fixed)

Branch `1961-mechjeb-second-core`, from `origin/experimental-native-modssupport` (2fbd127e, plan 1955).

**Status (partial):** the editor core is removed from the flight (`RemoveEditorShip`, with a targeted test). The
`RunSimulation` NRE is still open. Next step: a first-chance probe over every stage-stats module reachable from the
flight parts, to name the null (see "Not done / next steps"). The scenes test
`EditorShipTests.The_tracking_station_and_main_menu_scenes_start` also fails on a clean origin baseline (not this change).

## Goal and result

Goal: the MechJeb ascent runs with zero mod exceptions in 5 of 5 runs.

**Not met.** One fix is written (the editor's ship parts leave the flight, with a targeted test), but the
`MechJebModuleStageStats.RunSimulation` NullReferenceException still fires in the ascent. The fixed build passed
2 of 4 ascents (r2 passed; r3 and r4 raised one digested exception each, r1 was the diagnostic build before the fix
and passed). The null itself is not named.

## The second core (found)

Plan 1955 saw two cores dispatched and one on the provider's flight parts. The origin probe (`[1961]`, env
`PERIAPSIS_MJ_DIAG=1`, `MechJebStateProbe.NoteOrigin` at `NativePartHost.Create` and `PrefabOf`, and a first-dispatch line
in `Remember`) names it:

- **Core 1** is on a part built by `NativeModuleProvider.SupplyEditorCraft` (flight id 1, the editor's own id counter),
  not among `FlightPartsOfVessels()`. It is first dispatched from `GuiPass` inside `SupplyEditorCraft` itself, while the
  editor is open.
- **Core 2** is the flight part of the same name (flight id 1), listed among the provider's flight parts.

Cause of the leftover: `EndScene` removes the editor ship only when `_scene == Editor`, and `_scene` is set only on the
scene-start path. A craft built by `SupplyEditorCraft` without a scene start leaves `_scene` null, so
`EndSceneBeforeFlightParts` returned early and the editor's parts (and their cores) lived on into the flight. The engine
then sends them `OnGUI` on every pass (`SendToAll` reaches every live behaviour, whatever the part's state).

## Fix (uncommitted)

- `modhost/Runtime/NativeModuleProvider.cs`: `RemoveEditorShip(world)` (the old `EndScene` block, moved). It is called from
  `EndScene` (editor only, as before) and first in `EndSceneBeforeFlightParts`, whatever scene is tracked.
- `modhost/Tests/EditorShipTests.cs`: `A_flight_part_takes_the_editor_ship_parts_away` (corpus test): an editor craft is
  supplied, a flight part is created, the editor ship is empty afterwards. It passes.

## Harness runs (fixed build unless noted)

| Run | Build | Result | Exceptions |
|---|---|---|---|
| r1 | diagnostic, pre-fix | passed | 0 |
| r2 | fixed | passed | 0 |
| r3 | fixed | failed (one digested mod exception) | `MechJebModuleStageStats.RunSimulation` via `OnFixedUpdate` |
| r4 | fixed, `PERIAPSIS_MJ_DIAG=1` | failed (one digested mod exception) | `RunSimulation` via `OnGUI` (`MechJebModuleCustomInfoWindow.DrawGUI`) |

The r4 fault probe (`[1950]`) names `RunSimulation` at IL 643 (0x283), candidates `SimVesselManager.SetInitial`,
`WorldToV3Rotated`, `StartFuelFlowSimulationJob`. The census at that fault: 1 flight stage stats, dispatched, 0 with a
null field; both cores' managers and `_vessel` are set. The fault is therefore not a null in the fields the census reads.
The editor core is not the faulting one in r4 (the flight core is). Removing the editor core did not remove the NRE.

## Not done / next steps

- Name the null: a probe that reads the faulting `this`'s stats module and its `VesselState` at the first-chance fault,
  for every `MechJebModuleStageStats` reachable from the flight's parts (not only the dispatched cores), as plan 1950 proposed.
- The IL offset is approximate (nearest preceding IL offset); the candidate reads near 0x283 include inlined callees.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj` (incremental): 0 warnings, 0 errors (after the fix).
- Targeted test: `EditorShipTests.A_flight_part_takes_the_editor_ship_parts_away` passes (corpus env
  `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to the read-only install).
- `EditorShipTests.The_tracking_station_and_main_menu_scenes_start` fails with `MissingFieldException` ("Field not found: Sc...")
  in the scene start. Not touched by this change (its path is the scene start); not checked against a baseline in this plan.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, corpus env set): Data 1347 passed, ModHost.Native 381 passed
  (7 skipped), Sim 6209 passed, 6 failed, 1 skipped. The six failures are all `ChuteWobble329Tests` (sim chute physics), the same set
  plan 1955 recorded; not touched here.
- `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
