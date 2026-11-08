# 1566-hub-alarm-clock.md: the alarm clock in the space centre (hub)

**Status:** DONE (2026-11-08). Branch `1566-hub-alarm-clock`. Small sim helper plus head wiring; shared `AlarmClockWindow` changed only by one optional constructor argument.
**Fixes:** none (owner request, not in known-bugs).

## Problem (owner, 2026-11-08)

The alarm clock (plan 1391) is in the flight/map tool rail and the tracking station's top bar, not in the space centre, where the original has it. In the hub it is mainly for viewing: the alarms with the time left, delete, and warp to one.

## Change

- `HubView`: an Alarms button as the last icon of the right-hand rail (`ToolIcons.Alarm`, same tooltip as the flight's rail), `BindAlarms` builds the same `AlarmClockWindow` the flight and the station use (key `alarms`, placed left of the rail like the contracts panel), `ToggleAlarms` opens or closes it.
- `AlarmClockWindow`: optional `warpTo` handler. With it, every alarm that has not fired gets a Warp to button (disabled with the reason as its tooltip). Flight and station pass none, so they are unchanged. Three strings (`#PERI_al_warp_to`, `_tip`, `#PERI_al_cannot_warp_x`) in all seven languages.
- `DemoFreePlaySession.AlarmWarpRefusal(alarm)`: pure rule (already fired, due, or the craft kept in the session bars rails warp).
- `Boot.Hub`: `WarpHubToAlarm` sets the hub's skip target to the alarm's time, the same machinery as the sun button (steps limited by `AlarmLimitedStep`, so the step ends on the alarm, it fires, and the warp stops). `HandleFiredAlarms` opens the hub's window when an alarm fires in the space centre.
- Orbit-based alarms (apsis, SOI, node) are not offered in the hub (they need a vessel and plan); the hub's form makes manual and transfer-window alarms.
- **Transfer-window alarm (owner addition, every scene).** New `AlarmType.TransferWindow` (file name `AlarmTypeTransferWindow`, `[H]`; label `#PERI_sim_al_transfer`) and a form type in the shared `AlarmClockWindow`, so flight, map, station and hub all get it, with a Destination choice (the other bodies of the home body's primary) and the margin box. No transfer-window code existed (only `HohmannPhase`/`HohmannPlanner` for a vessel's own plan), so `sim/Alarms/TransferWindows.cs` is new, pure: the next time the destination leads the origin by `HohmannPhase.RequiredLeadAngle(a1, a2)`, each longitude from the body's own elements (node + periapsis + true anomaly at that UT, so eccentricity is honoured; inclination ignored: coplanar approximation), found by a scan of a synodic period over 360 steps and bisection, within two synodic periods. Arrival = departure + the Hohmann transfer time. `DemoFreePlaySession.AddTransferWindowAlarm(dest, margin)` sets the alarm (event = departure, description holds the arrival date, no vessel); `TransferDestinations()`. Origin is always the home body (`PadBodyId`), as the owner specified. A transfer-window alarm is never re-predicted (the planets' orbits do not change).

## Outcome (harness `alarm-clock`, passed, no failures)

Hub: alarm 120 s ahead listed as "in 2m 00s - Year 1, Day 1, 03:16:33"; Warp to ended 0.000 s past the alarm with the warp back at 1x; the form listed six destinations (Moho, Eve, Duna, Dres, Jool, Eeloo) and set "Kerbin to Moho transfer window" 100,564 s ahead (arrival Year 1, Day 129). The flight's form made a transfer-window alarm too; station and flight segments as before (flight warp ended 0.066 s past the alarm). The harness view is 648 px high and the flight's tool panels are not clamped to the screen, so the harness slides a tall alarm window up before clicking its form (`KeepOnScreen`); the window itself was not changed for that. Quick tier: Data 1320 and Sim 5823 passed (before the transfer-window addition; `AlarmClockTests` 23 passed after it).

## Checks

- `AlarmClockTests`: `A_transfer_window_has_the_hohmann_lead_angle_at_departure_and_repeats_every_synodic_period` (inner and outer destination: lead angle at departure to 1e-6, arrival = Hohmann transfer time, within one synodic period, the next window one synodic period later), `Transfer_destinations_are_...`, `A_transfer_window_alarm_in_the_session_...`; the harness sets one through the hub's form.
- `AlarmClockTests.Warp_to_an_alarm_is_refused_when_it_fired_or_is_due_and_allowed_for_a_pending_one`.
- `-harness alarm-clock` gained a space-centre segment before the station's: button visible, window opens on screen, row shows "in ..." time left, Warp to enabled, click, the clock ends within 3 s past the alarm with the warp stopped, row shows "fired" without Warp to, alarm sound starts as often as the settings say, Delete removes alarm and row. The station and flight segments then run as before.
