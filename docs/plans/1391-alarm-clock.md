# 1391 - The alarm clock (stock feature)

**Status:** DONE. Shared `sim/` plus the Godot head. **Branch:** `1391-alarm-clock`. Replaces the backlog stub `alarm-clock` (deleted).

> **Dated note, 2026-11-19 (plan 1808).** The decision below that the clock "belongs in the game itself, not as support for the alarm-clock mod" is reversed on the owner's
> new request. The clock is now a bundled mod (`mods/AlarmClock`, id `AlarmClock`), reached from the core only through the session hooks and save files of plan 1808. Its
> session side moved to `mods/AlarmClock/Sim`; the window and the rail, hub and station buttons still sit in the Godot head (plan 1808, Head step, open). The file
> (`alarms.cfg`) and its save-point copies keep their names, so existing saves are read unchanged.

## Owner request (2026-11-02)

An alarm clock belongs in the game itself (the original's `AlarmClockScenario`), not as support for the alarm-clock mod. At least: manual alarms (a time and a title, optionally a vessel), manoeuvre-node alarms (a margin, and the burn-time margin option), sphere-of-influence change alarms (before the vessel leaves or enters a sphere on its predicted path), and apoapsis/periapsis if cheap. The warp drops out before an alarm and stops at it; an alarm sound; a list window on the tool rail in flight, the map and the tracking station (add, delete, edit); alarms fire for any vessel (message plus a switch-to option); saved as the original's scenario keys.

## Census of the install (the plan's first step)

`AlarmClockScenario` is in 45 of the install's saves (all `scene = 5, 6, 7, 8`); the others have an empty `ALARMS` node. The saves hold **one** alarm (six copies of it in the Luna multiplayer saves), so the `type` values seen are exactly one:

| `type` | seen | keys |
|---|---|---|
| `AlarmTypeManeuver` | 6 copies of one alarm | `id title description ut eventOffset triggered actioned vesselId actionWarp actionMessage actionSound actionDelete maneuverUT maneuverStartBurnUT marginEntry useBurnTimeMargin` |

Scenario keys: `UIUpdatePeriod` 0.1, `warpChangeTimeSafteyMultiplier` (sic) 1.20000005, `warpChangeIndicatorDuration` 3; `SETTINGS`: `defaultRawTime` 300, `defaultManeuverMargin` 60, `soundName` Classic, `soundRepeats` 3 (a fresh game has `soundRepeats = 3` and an empty `ALARMS`).

Reading the one alarm gives the time rule: `maneuverStartBurnUT` = `maneuverUT` less half the burn (15.2 s here); with `useBurnTimeMargin = True`, `ut` = `maneuverStartBurnUT` less `marginEntry` (60 s) and `eventOffset` = `maneuverUT` less `ut` (75.2 s). `actionWarp = KillWarp`, `actionMessage = Yes`, `actionSound = False`. `vesselId` is the original's numeric persistent id; ours is the vessel's `pid` (a string, plan 777).

The other type names are [H]: `AlarmTypeRaw`, `AlarmTypeSOI`, `AlarmTypeApoapsis`, `AlarmTypePeriapsis` follow the one seen, and the original's own other types (transfer window, node crossings, closest approach, crew, contract) are not in the install's data; they are not built. The alarm sound is **`GameData/Squad/Alarms/Sounds/Classic.wav`** (the install holds 15 more clips beside it, named by `soundName`; the settings key picks one).

## Solution

- **`sim/Alarms/AlarmClock.cs`** (pure): `Alarm` (the original's keys), `AlarmClockSettings`, `AlarmClock` (add raw / manoeuvre / event alarms, remove, rename, reschedule, `SetMargin`, `MoveEvent`, acknowledge, `Fire(now)`, `NextPendingUt`, the warp rule `LimitWarpRate`, `LimitStepSeconds`, `ToCfg`/`Parse`).
  - Times: raw = the time; manoeuvre = the node's time (or the burn's start with `useBurnTimeMargin`) less the margin, `eventOffset` kept as the census alarm has it; SOI, apoapsis and periapsis = the event less the margin.
  - **Warp:** the requested rate is cut to `time left / (1.2 x 1 s)` (the original's `warpChangeTimeSafteyMultiplier` times a one-second look-ahead, [H] for the second), never below 1x, so it eases down and is 1x about a second from the alarm. The session applies it inside `ClampWarpRate`, so every path that asks (keys, bar, warp-to-time, the space centre's and the station's own clamps) sees it. The space centre and the station keep their rate unclamped between requests: `StepHubClock` limits it each frame and, once it has run down to 1x ahead of an alarm (the space centre's clock stands still at 1x), passes the last seconds in one step that ends on the alarm. `AlarmLimitedStep` stops a skip to the morning at an alarm.
  - Firing: the first `Step` at or after the time marks it triggered, posts a toast message (`Alarm: <title>`), kills the warp (`actionWarp`) and queues the alarm for the head (`TakeFiredAlarms`, `TakeWarpKillRequest`). An alarm that came due while the game was away fires on the first step after a load.
- **`sim/Alarms/AlarmEvents.cs`** (pure): `NextApsisUt` from the mean anomaly; `SoiCrossings` from a `ForwardOrbitPath.Result` (the segment end for `NextBodyId`, then each patch's exit; entering = the new body is a child of the current one).
- **`sim/Presentation/DemoFreePlaySession.Alarms.cs`**: the clock held by the session (`UseAlarmClock`, the head shares one per game), `TickAlarms` from `Step` (every scene), `AddManualAlarm`, `AddManoeuvreAlarm` (node and `ManoeuvreBurnStartUt`), `AddSoiAlarm`, `AddApsisAlarm`, vessel lookup by `pid`, and a 0.5 s re-prediction that moves a vessel's SOI/apsis alarms with its path (a burn moves the apoapsis, the alarm follows with its margin kept; a move under 0.5 s is ignored).
- **Save:** `alarms.cfg` in the game's folder, the original's `SCENARIO` node (`name = AlarmClockScenario`, the three top keys, `ALARMS`/`ALARM`, `SETTINGS`; plus our `defaultEventMargin`), written at every change; a copy beside each save point (`<name>.alarms.snap`, restored by a quickload with the career and messages), deleted with the save point. Same pattern as `messages.cfg`.
- **Head:** `AlarmClockWindow` (a `DraggablePanel`, key `alarms`): the alarms in time order with type, title, countdown, date, vessel and Switch / Dismiss / Edit / Delete; a form for the five types (vessel list, node list, burn-margin check box, margin or delay as seconds or `5m`, `1h 30m`, `2d`); refusals say why (no SOI change, no apsis, no node). The rail's **Alarms** button (new icon) opens it in flight and the map (the one HUD); the tracking station, which has no rail, has an Alarms button in its top bar. When an alarm fires the window opens itself, the alarm sound plays (`Squad/Alarms/Sounds/<soundName>`, `soundRepeats` times, at the interface volume), the warp goes to 1x. Switch calls `SwitchControlTo`.

## Not done

- No transfer-window, node-crossing, closest-approach, crew or contract alarm types (not in the install's data; the window's type row is the one place to add them). No game-pause action (`actionWarp` knows `KillWarp` and `DoNothing`).
- No alarm button in the space centre's own rail (an alarm fires there and sounds, the station has the window). An alarm for a manoeuvre node does not follow a node that is moved afterwards (as in the original, which stores `maneuverUT`).
- The warp-change indicator duration (`warpChangeIndicatorDuration`) is stored and written but the head shows no indicator beyond the bar's own rate.

## Tests

`tests/Periapsis.Sim.Tests/AlarmClockTests.cs` (18, no trait): trigger times of every type (the census alarm's numbers), margin edits and event moves, re-arming and delete-on-fire, the warp cut as a function and through `ClampWarpRate` on a session (fires, kills the warp, posts, releases the clamp), step cut, vessel lookup by `pid`, the manoeuvre alarm from a real planned node, the SOI crossing time of a real `ForwardOrbitPath` fly-by (enter then leave), the apsis time, the census scenario read back with every key, a write/read round trip of all five types, foreign text, the game folder's file and save-point copy, typed times. Harness `alarm-clock` (`godot/Scripts/Harness/Hub/AlarmClockCheck.cs`, by numbers, `harness-alarm-clock.json`, `alarm-clock-*.png`).
