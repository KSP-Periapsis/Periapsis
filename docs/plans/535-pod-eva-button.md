# 535 - The pod's part window greys EVA out like the crew window

**Problem (owner, 2026-10-23, after plan 520).** The crew window's EVA button is disabled with the reason as tooltip, but the crewed part's own part window still showed "Go EVA: name" lit, with the weaker rule `controlled craft and not crashed` (it ignored the Astronaut Complex level).

**Fix.** `PartActions.GetAvailableActions` takes each `GoEva:<name>` action's enabled state and reason from `DemoFreePlaySession.EvaRefusal(name)` (the check `GoEva` itself opens with), so the two windows and the press cannot disagree; on a craft that is not the controlled one it stays "not available". `PartWindow` (Godot) sets the disabled action row's reason as the button tooltip (the label already carries it in brackets). The key binding (`CrewInputRules`) goes through `GoEva`, which already refuses with the same text.

**Test.** `Facilities417Tests.Part_window_EVA_action_is_disabled_with_the_facility_reason`: enabled on the pad, disabled in space at level 1 with "Needs Astronaut Complex level 2", the row text carries it, and executing it returns the same text.

## Outcome

Targeted tests pass (3 of 3: the new one, `GoEva_NeedsTheCrewMemberInThatPart`, `Level_one_refuses_EVA_in_space`).
