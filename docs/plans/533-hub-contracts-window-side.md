# 533 - The hub's contracts window opens beside the right-hand rail

**Problem (owner, 2026-10-23):** after plan 510 moved the Contracts button into the hub's right-hand rail, the window still opened under the title panel at the left.

**Change:** `HubView.Place` puts the (unmoved) `ContractsWindow` left of the rail, level with the rail's top (not above `UiTheme.WindowTopInset`), clamped inside the screen, so it sits next to its button as the flight tracker does.

**Check:** `-harness facilities` opens the window and checks it is left of the rail, starts at the rail's top and lies inside the screen; it saves `facilities-hub-contracts`.

## Outcome

At 1152x648: window rect (690, 78) size (360, 78); rail rect (1056, 74) size (78, 115). Window ends at x=1050, 6 px left of the rail. All checks passed.
