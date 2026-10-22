# 520 - A person on a ladder takes the craft's situation; EVA greyed with its reason

## Problem
Owner report 2026-10-22: a crew member on the ladder of a craft floating in the sea got an EVA report for "flying low", not "splashed down". A person holding a ladder is in flight physics (not landed, not swimming), so every situation reader (science, contracts, crew log, vessel list, HUD) saw them as flying.
Second item (owner): when EVA is not possible the button should be greyed with the reason as a tooltip, not an error after the press; a facility block names the building and level ("Needs Astronaut Complex level 2").

## Change
- `DemoFreePlaySession.HeldHostIndex`: the craft a person holds by a ladder (the hold record's host), or -1.
- `IsVesselLanded` and `IsSplashedVessel` follow the host first. A person alone keeps the old rules (standing: landed; swimming: splashed). Science, `PrimarySituation`, vessel list and contract observation now read `IsVesselLanded` instead of `IsLanded || _evaOnGround`.
- `EvaRefusal(crewName)`: the cheap check `GoEva` opens with (crewed craft, astronaut complex level, aboard); `GoEva` calls it. `EvaFacilityRefusal` now says "Needs <building> level N" (lowest level whose limits allow EVA).
- Godot `CrewPanel`: the EVA button (details and portrait menu) is disabled each refresh with `EvaRefusal` as tooltip.

## Tests
`EvaLadderSituation520Tests`: ladder of a floating craft is splashed (situation, science, vessel list), after the jump swimming is splashed; ladder of a landed craft is landed (not flying low); `EvaRefusal` cases.

## Outcome
Targeted tests green (ladder, splash, science, facilities). A ladder in flight reads the flight situation of the person's own position, as before. Facility-level wording is not covered by a new fixture test.
