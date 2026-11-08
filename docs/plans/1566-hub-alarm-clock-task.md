# 1566-hub-alarm-clock-task.md

Task doc for plan 1566 (done in one pass by the owner's pre-approval).

1. `AlarmWarpRefusal` in `DemoFreePlaySession.Alarms.cs` plus its test in `AlarmClockTests`.
2. `AlarmClockWindow`: optional `warpTo`; Warp to buttons on pending rows; strings in the seven language files.
3. `HubView`: rail button, `BindAlarms`, `ToggleAlarms`, placement and stacking.
4. `Boot.Hub`: bind with `WarpHubToAlarm`; `Boot.Alarms`: open the hub's window on a fired alarm.
5. Extend `-harness alarm-clock` with the space-centre segment; run it (numbers, no screenshot); quick tier and the targeted tests.
