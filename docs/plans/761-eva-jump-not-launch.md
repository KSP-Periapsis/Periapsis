# 761 - A person jumping is not a launch

**Owner report (2026-10-30):** a crew member on EVA jumping still counts as launching a craft.

## Diagnosis
Plan 640 already kept a person out of the first-launch milestone (`ContractEngine.Milestones`: `!v.IsPerson`). Two paths still treated a hop as a craft event:
- The contract observation (`ContractObservationOf`) called the primary vessel "on the pad" (`PreLaunch`) whenever the pad latch was set, also when the primary was a person who had stepped off; the hop then read as leaving the launch site.
- `GoalMet` for the flying goal (the Launch milestone contract's parameter and "reach flying" contracts) accepted a person whose situation read Flying.

## Change
A person (`VesselKind.Eva`) is never `PreLaunch` (it is Landed on the ground), and the flying goal needs a vessel. EVA science and the EVA-only waypoints are unchanged (they read the situation of the person as before).
Flags and debris are not observed at all (`ContractObservationOf` returns null for flags, fixtures, space objects).
Launch charge, revert bookkeeping, funds and reputation launch marks are set at spawn from a launch, not by situation, so a jump cannot trigger them.

## Tests
`Contracts640Tests.A_person_alone_jumping_on_the_pad_is_not_a_launch_or_the_flying_goal`; the existing craft-launch tests still pass.
