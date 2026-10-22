# Backlog stub — active contracts visible in the editor

**Goal (owner, 2026-10-21).** While building in the VAB/SPH, the player can see their active contracts and what each one
asks for, so they can build for the mission.

**Notes.**
- The original shows the active contracts in the editor through its contracts app. Default to that, and read its
  look and behaviour from the existing Mission Control and contracts UI (plans 421, 422, 426, 427).
- At minimum: a toggleable panel in the editor listing active contracts with their parameters (target body, situation,
  part tests, and so on). Use the UI kit so it matches the other part windows.
- The same contracts panel also gets a button in the hub's button bar, so contracts can be checked from the space centre
  without opening Mission Control (owner, 2026-10-21). Build one panel and reuse it in both places.
- In flight, the contracts panel lights each parameter up in green while it is met, e.g. "altitude between X and Y" and
  "speed below Z", so the player sees when the conditions line up. It goes back to normal when the condition stops being
  met, unless the parameter is already complete (owner, 2026-10-21). The original colours completed parameters, so this
  follows it. Live green for conditions met right now is an owner design choice if the original does not do it.
- The situation ("splashed down at Kerbin", "flying over…", "in orbit around…") is currently only in the contract's text.
  It should also be its own parameter row under the contract, next to altitude and speed, and turn green while
  the vessel is in that situation and body (owner, 2026-10-21).
- Each contract in that panel shows its number and its one to three difficulty stars the way Mission Control and the flight tracker do
  (plan 484: `MissionControlModel.NumberedTitleOf`, `ContractPrestigeRules.Stars`, `UiKit.Stars`), and a survey waypoint row has the
  same "Set as target" button as the flight tracker's (`ContractsWindow`). Reuse that window rather than writing a third list.
- Nice to have: mark contract parameters that the current craft can already meet, such as a required part being on board.
  This is an owner design choice if it goes beyond the original.
