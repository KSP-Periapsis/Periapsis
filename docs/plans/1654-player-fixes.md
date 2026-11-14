# Plan 1654: alarm Switch at the space centre, the empty manoeuvre panel's title, moons hidden at far zoom

## Problem

Owner, 2026-11-14, while playing:

1. "I set an alarm on my craft for [a] transfer node. Choose warp to, then it went off after a little while, but i cannot choose 'Switch' because it says its already controlled, but I am in the hub."
2. "Manoeuvre planner window when empty, header says 'delta-v node <<1>>/<<2>>'" and "it can says Node(s), but why the delta-v part".
3. "When zoomed far out in map view, so you see multiple planets, we should just hide the moons".

## Cause

1. `DemoFreePlaySession.AlarmSwitchRefusal` refused the primary vessel as "already controlled". At the space centre and the tracking station no craft is flown, but the last flown vessel is still the primary, so its alarm could never be switched to. The session's `Frozen` flag cannot tell the scenes apart: the hub's clock unfreezes the session for the step an alarm fires in, and the window rebuilds its rows inside that step. And the hub's Switch only moved control (`SwitchControlTo`); it never left the hub for the flight.
2. Two lines of every language file named `#PERI_man_title`: the panel's empty title ("MANOEUVRE") and the node counter ("delta-v   node <<1>>/<<2>>"). The later one won, so the empty panel showed the counter's raw markers. `#PERI_al_no_vessel` and `#PERI_al_vessel` were also named twice (the later one silently won; same meaning, different case or word).
3. The map's moon rule (plan 382) only faded moons outside the focus's family to a faint line and kept their discs; the focused planet's own moons were always drawn in full, with names, however far out.

## Fix

1. `AlarmSwitchRefusal(alarm, outsideFlight)`: the primary is not refused outside the flight. `AlarmClockWindow` takes `outsideFlight` (the hub's and the station's windows pass true). The hub's and the station's Switch go through `Boot.SwitchFromAlarmOutsideFlight`: take control when the alarm's craft is not the primary, leave the station, and enter the flight of the primary, the same path as the station's Fly (`EnterFlightOfPrimary`, split out of `FlyFromTrackingStation`). The flight's map uses the flight HUD's window, where the primary is still refused (it is flown) and another craft is switched to as before.
2. `#PERI_man_title` is "Nodes" (the empty panel), `#PERI_man_title_node` "Node <<1>>/<<2>>"; `ManoeuvreEditing.TitleText` picks one. All seven languages. The second `#PERI_al_no_vessel` (a switch refusal reason) is `#PERI_al_no_vessel_reason`; the duplicate `#PERI_al_vessel` line is gone. New tests: no language file names a key twice; no key the code asks for with no values holds a `<<n>>` marker (the grep found no other such key).
3. `OrbitLines.MoonScreenFade`: in the map a moon (any parent but the star) whose orbit is at most `MoonHidePixels` (6) of radius on screen is hidden, in full from `MoonShowPixels` (12), smooth between. It multiplies the moon's line alpha in `OrbitLines.Sample` from the pixel size already computed there (no new sampling) and is kept per moon in `OrbitLineSet.MoonFade`; `MapView.BodyLinesFade` multiplies by it, so the disc and the name go with the line, and a hidden moon is no pick target. Kept moons (`OrbitLineQuery.KeepMoonIds`, filled by `MapView.FillKeptMoons` without allocation): the focus, the view's body (the craft's), the primary's dominant body, the target body, contract bodies, and each body a patch or planned patch of last frame's lines enters. No projection (`PixelsPerRadian` 0): nothing is hidden.

**Fixes:** owner reports of 2026-11-14 (not in `known-bugs.md`).

## Checks

- `AlarmClockTests` (refusal outside flight), `ManoeuvreEditing270Tests.The_title_counts_the_nodes_and_reads_Nodes_with_none`, `OwnTextTests` (two new), `OrbitLines269Tests.A_moon_hides_at_far_zoom_unless_kept`.
- `-harness alarm-clock`: a new section after the flight: an alarm on the flown craft, the space centre, Warp to, fired, Switch enabled, clicked, the flight of that craft (`alarm-clock-hub-switch.png`).
- `-harness manoeuvre` reads the empty title and "Node 1/2", "Node 2/2".
- `PERIAPSIS_MAP_PHASE=moons -harness map -site orbit`: far (4e10 m) no moon line, disc or name; near (8e7 m) the home body's moons drawn (`map-moons-far.png`, `map-moons-near.png`).
