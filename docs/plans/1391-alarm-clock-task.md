# 1391 - Alarm clock: task

Read `1391-alarm-clock.md` first (census, rules, what is not done).

1. `sim/Alarms/AlarmClock.cs`, `AlarmEvents.cs`, `AlarmTexts.cs`: pure logic, no session, no engine.
2. `DemoFreePlaySession.Alarms.cs`; `Step` calls `TickAlarms`; `ClampWarpRateCore` starts with `Alarms.LimitWarpRate`.
3. `GameFolder.ReadAlarms` / `WriteAlarms` / the `.alarms.snap` copy, restore and delete.
4. Head: `AlarmStore` (per game), `AlarmClockWindow`, the rail's Alarms tool, the tracking station's button, `Boot.Alarms.cs` (sound, window), `FlightSound.PlayAlarm`, `StepHubClock` limits.
5. Tests: `AlarmClockTests`; harness `alarm-clock`. Quick tier plus the targeted class; the full suite is the orchestrator's.
6. Delete the backlog stub and its README row. No commit until asked.
