# Plan 1654 task

Let an alarm's Switch at the space centre and the tracking station take the player to that craft's flight; give the manoeuvre panel "Nodes" / "Node 1/2" titles with one key each in all seven languages (and no key named twice in a language file); hide moons in the map whose orbit is a speck on screen, unless kept.

Verify: `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental` (0 warnings), quick tier (two `Passed!` lines), `-harness alarm-clock`, `-harness manoeuvre -site orbit`, `PERIAPSIS_MAP_PHASE=moons -harness map -site orbit`.

## Outcome

- `-harness alarm-clock` (1600x900, low quality, fresh temp saves): `failures: []`. Before the window fix the same new section failed with the owner's text ("Cannot switch: already controlled"): the alarm fires inside the hub clock's step, when the session is briefly not frozen, and the row was built then. After: Switch enabled, clicked, the hub left, the flown vessel id equals the alarm's (`hubSwitchVesselId` = `hubSwitchFlownVesselId`). `alarm-clock-hub-switch.png`.
- `-harness manoeuvre -site orbit`: `failures: []`; empty title "Nodes" with 0 nodes, "Node 1/2" and "Node 2/2" with two.
- `PERIAPSIS_MAP_PHASE=moons -harness map -site orbit`: `failures: []`; at 4e10 m no moon has a line, disc or name (9 of 9 moons); at 8e7 m the home body's two moons have lines at alpha 1 and discs. `map-moons-far.png`, `map-moons-near.png` read: the far view shows the planets' orbits and names only, the near view the home system's moon orbit and names.

Not verified: the tracking station's alarm Switch was not driven by the harness (the code path is the hub's plus `LeaveTrackingStation`, the same as the station's Fly); the moon fade's frame cost was not measured (one dictionary write per moon per frame, the pixel size was already computed).
