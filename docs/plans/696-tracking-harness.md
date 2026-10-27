# 696: `-harness tracking` failures on main

**Fixes:** the four failures of `-harness tracking` found by plan 692 ("control must move to the low flyer", "a refused rate must show the refusal on the bar", "control must return to the orbiter", "Fly must switch control once").

## Outcome

None was a game bug; the harness script was stale after two later rules. `-harness tracking` passes.

- **Low flyer, refused-rate bar, return to orbiter (one cause).** Plan 639 destroys a vessel in the air that is unloaded on a falling path (slower than circular). The fixture's flyer (30 km, circular) was destroyed by the 1000x warp that ran before the refusal check, so `SwitchControlTo` answered "no such vessel" and the two checks after it failed with it. The check now runs before the 1000x warp, and the flyer sits on a path just faster than circular at its lowest point (periapsis 30 km, e 0.02) so it is still there then. A check message now names the refusal.
- **Fly.** Terminating the controlled orbiter (the step before) hands control to the debris, so Fly on the debris switched nothing. Fly now goes to whichever of the debris and its neighbour is not the controlled one.
