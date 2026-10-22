# 492 - the contracts panel in the editor and the space centre, live green conditions, green test tiles

Built from the backlog stub `editor-contracts-panel` (deleted), with two owner additions of 2026-10-22 (the green catalogue tile, the biome row). Builds on plan 484 (`ContractsWindow`, stars, numbers, "Set as target") and plans 421/422.

Numbering: this was 486 while it was built and was renumbered to 492 at merge (486 is the cache/loading/sun plan). The "Plan 486" comments on the contracts panel, the condition rows, `ContractTestLabelOf`, the `Test` button look, `ContractsPanel486Tests` and `MissionControlCheck.Panel486.cs` mean this plan; the other "Plan 486" comments are the cache plan's.

## Goal

While building, and from the space centre, the player sees their active contracts and what each asks for. In flight the conditions light up green while the vessel is inside them.

## Outcome

- **One panel, three places.** `ContractsWindow` (the flight tracker) is reused as is, with stars, the "#7" number and the waypoint's "Set as target". The editor's top bar has a **Contracts** button in its existing button row (after Crew; hidden in a game without contracts) that opens the panel left of the crew window at the staging column's height, so it never touches the strip under the top bar (career bar, limits line) that another plan is moving. The space centre's title panel has the same button (`HubView.ContractsButton`, `ToggleContracts`), the panel hangs under it. Both use `AutoRefresh`; the flight HUD refreshes its own and is `Live`.
- **Condition rows** (`MissionControlParameter.Conditions`, `MissionControlCondition`): a part test shows **Situation: splashed down at Home** as a row of its own beside the altitude, speed and air-density limits; a satellite's orbit shows apoapsis, periapsis and inclination as rows; a survey waypoint adds **Biome: Shores** (the biome at its site). The lines of the same text give way to the rows, so nothing shows twice; Mission Control's detail shows the same rows.
- **Green.** A completed parameter and its rows are green (the original colours completed ones). With `Tracker(live: true)` each row is read against the vessel the player flies (`ContractEngine.LiveTest`, `OrbitMatchOf`, `GoalMet`, the observation's new `Biome`) and is green while it holds and back to normal when it stops, unless the parameter is complete. Live green is an owner design choice. The panel reads the live vessel at most five times a second, and the tracker signature includes the lit rows so rows are redrawn only when one changes.
- **Green test tile.** A catalogue tile of a part an accepted contract still asks to test is a green tile (`UiKit.ButtonLook.Test`, `UiTheme.TestFill`) with "Test for #7" in its tooltip (`DemoFreePlaySession.ContractTestLabelOf`, `CataloguePanel.ContractTest`). It follows contracts accepted, finished or cancelled (polled twice a second). There is no contract-granted experimental part in the game yet; when there is, its tile takes the same look through the same hook.
- Not done: marking parameters the current craft can already meet (the stub's "nice to have").
- No contract carries a biome requirement of its own (the generator makes none); the biome row exists for survey sites. "At the launch site" is a situation, so it is the situation row.

## Tests and harness

`ContractsPanel486Tests` (the live reading per situation, the rows, complete keeps them lit, the signature, the label). Harness: `-harness mission-control` block `MissionControlCheck.Panel486.cs`: `ec-hub`, `ec-editor` (panel and a green tile), `ec-flight` (situation and speed rows green on the pad).
