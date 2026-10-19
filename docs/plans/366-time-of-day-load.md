# 366-time-of-day-load.md — A game saved by day loads by day

## Goal
The universal time, the planets' places and so the sun and the hub clock come back exactly as saved, from every save path (F5, pause menu, autosave, save on quit) and from the hub or the flight.

## Problem
Symptom: a game saved in daylight loaded at night.

Two causes, both on the load side (the saved UT was right: every save path writes `World.UniversalTime`, and the hub's warp steps the session, so it is in that clock):

1. `World.SetUniversalTime` (used by `FlightResume.Apply`) moved only the clock. A resume creates its session at UT 0, so the bodies stayed at their UT 0 places; the body rotation angle follows the clock, but the star's direction from the home planet did not. Lighting and the hub sky read the body places, the hub clock read the propagator at the real UT, so they disagreed. The error grows with the saved UT (about a degree a day), so a game warped a few weeks on lit the pad at the wrong hour.
2. `World.FromFlightSave` set the loaded clock to the newest vessel epoch and ignored the saved `UT` pair. A save taken in the space centre holds no vessel, so it loaded at UT 0 (a different time of day altogether, and the hub's warp-to-day lost); a craft sitting on rails from an earlier epoch loaded at that epoch.

Rotation periods and phases (plan 347) and the hub camera were not at fault: they follow the clock.

## Solution
- `SetUniversalTime` also moves the bodies (and their velocities) to that time when the catalogue has ephemerides. Vessels are still not re-propagated.
- `FromFlightSave` reads the FLIGHTSTATE `UT` pair and takes the larger of it and the newest vessel epoch (old saves without the pair behave as before).

## File Changes Summary
| File | Change | Rationale |
|------|--------|-----------|
| `sim/World/World.cs` | Modify | Bodies follow `SetUniversalTime`; load reads the saved UT |
| `tests/Periapsis.Sim.Tests/TimeOfDayLoad366Tests.cs` | New | Round-trip tests |

## Implementation Order
1. World changes. 2. Tests (they fail without the fix). 3. Full suite.

## Verification
- Unit: a session warped on rails by days, saved, resumed into a fresh session: same UT, same pad solar time, same body places, sun direction equal to the propagator's. A hub save with no vessel keeps its UT. A saved UT later than the vessel epoch wins.
- Not run: a live Godot launch for F5, pause-menu, autosave and quit saves; all four write the same `World` text, so the round-trip tests cover them.
