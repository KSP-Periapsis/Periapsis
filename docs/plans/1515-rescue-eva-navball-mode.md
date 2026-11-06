# Plan 1515: rescue needs EVA, clickable navball mode, automatic mode holds in a burn

**Status:** done. **Branch:** 1515-rescue-eva-navball-mode.

## Problem
1. A rescue (a stranded person, alone or in a compound recovery) was offered while the astronaut complex did not yet let crew go outside, so it could not be finished. The install's `Contracts.cfg` states no such gate (`AllowKerbalRescue` is a plain flag), so the rule is ours, `[H]`, using the rule the game already has (`EvaFacilityRefusal`: the astronaut complex's `Eva` limit; the home body's surface is exempt there, a rescue is in space).
2. The navball mode chip (SURFACE/ORBIT/TARGET) did nothing when clicked.
3. The automatic navball view flipped to or from the target view in the middle of a burn when the target distance crossed 2000/2500 m.

## Change
1. `ContractWorldInfo.EvaAllowed` (`EvaUnlocked`; true when the game is not asked): `MakeRescue` draws no person rescue and no compound recovery while it is false (a part-only recovery stays). `ContractEngine.EvaBlocked`: a contract with a rescue-person parameter cancelled or declined while EVA is locked costs nothing (`CancelReward`/`DeclineReward`, so the preview agrees). The session feeds `LimitsOf(AstronautComplex).Eva != false`.
2. `NavballView.ModeCycleRequested`, raised by a left click on the chip (pointing-hand cursor, tooltip `#PERI_navball_mode_tooltip` in 7 languages); `Boot` calls `CycleViewMode()`, the mode key's own call (Auto, Surface, Orbit, Target, Rover).
3. `EffectiveViewMode` (owner design choice, an improvement on the original): while the throttle is above zero, the craft thrusts or an RCS thruster fires, Auto returns the mode it last had before the burn; it is worked out again when they are idle.

## Tests
`Contracts609Tests.Plan1515_*` (no person offered with EVA locked, offered once unlocked; a locked accepted rescue cancels with no change in funds and an empty preview); `Targeting414Tests.Plan1515_*` (a burn carrying the target to 3000 m keeps Target until the throttle is idle).
