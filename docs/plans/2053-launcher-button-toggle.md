# Plan 2053: launcher button toggle (press again closes the window), and MechJeb's rail tile hidden

**Scope:** the native mod host's toolbar stand-in (`modhost/Stubs/Assembly-CSharp/Toolbar.cs`), the provider's press path
(`modhost/Runtime/NativeModuleProvider.cs`: `ToolbarButtons`, `ToolbarPress`), the flight tool rail (`godot/Scripts/Ui/ToolRail.cs`), and a
data list of hidden rail buttons (`sim/World/ExternalToolbarRail.cs`). Follows plan 2024's open item (a), which had stopped at "owner decision
needed"; the owner has since reported the behaviour as a bug.

## Problem

Owner report: the Changelog button on the tool rail (Kerbal Changelog's app-launcher button) opens its window, but a second press does not
close it.

## Cause

Kerbal Changelog's own press callback (`onTrue`) ends by calling `SetFalse(true)` on its button, and it gives no `onFalse` (plan 2024, IL).
So after the first press the stand-in's button is off, while the window is open. The rail shows it off, and the next press is a fresh
`onTrue`: the mod opens (replaces) its window again, so the window never closes.

The press path itself was correct: `ApplicationLauncherButton.Press` toggles on `IsOn`, the rail rebuilds on a state change, and the mod's
`SetTrue`/`SetFalse` set the state. The gap is that nothing closes a window whose button the mod has left off, and the rail cannot show that
the window is open.

## Fix

Generic for every app-launcher button, not Changelog-specific:

- **Shown state.** A button is shown on while its own state is on, or while the window its press opened is still open
  (`PeriapsisOpenedByPress` on the stand-in button, and the provider's `ShownOn`). The rail lights it, so the highlight shows the window is open.
- **Second press closes.** When the button is shown on but its own state is off, a press runs the mod's `SetFalse(true)` (its `onFalse`, if any),
  clears the flag, and hides the open windows of the button's mod with the same hidden set a window's close X uses (`HideWindowsOf`).
- **Reopen.** A press that opens a window clears that mod's earlier hidden windows (`ForgetHiddenWindowsOf`), so the window shows again.
- **The flag is set after the mouse-up pass,** only when the press ran `onTrue`, the mod left the button off, and a window of its mod is open.
- **The mod's own SetFalse** clears the flag (its window was closed by the mod).
- **Window matching** is the existing rule (a window's owner shares the most leading namespace segments with a button's owner; a canvas window
  by its anchor's button), factored into `ButtonForWindow`.

The stock model is unchanged for a mod that keeps its button on (MechJeb, Dynamic Battery Storage, FAR, SCANsat): their `IsOn` stays true and
the flag is never set.

## MechJeb's rail tile (owner decision, 2026-11-25)

MechJeb's own on-screen MechJeb tab opens the same menu as its "MJ" rail tile, so the tile is hidden. This is data, not code: `ExternalToolbarRail.Hidden`
(owner, with reason). The rail (`ToolRail.SetExternalButtons`) drops listed buttons before it draws them. The provider still lists the button, and a
press still reaches it (the on-screen tab and `-harness` clicks use the provider).

The list matches the button's owner, not its key. The key is `toolbar/<index>/<owner>`, and the index moves when another mod's button is added
first; the owner does not.

## Tests

- `modhost/Tests/ApplicationLauncherToggleTests.cs` (no install): press on/off runs the callbacks; a mod that turns its button off inside its
  press callback leaves it off and the next press runs `onTrue` again; the mod's SetFalse clears the flag; SetTrue without a call; a throwing
  callback.
- `tests/Periapsis.Sim.Tests/ExternalToolbarRailTests.cs`: the rail skips a listed owner and keeps the others in order; the hidden list names MechJeb
  with a reason; a list with nothing hidden passes every button.
- Harness, `editor-part-mods -mods-button-lifecycle` (`godot/Scripts/Harness/Editor/EditorCheck.ModScenes.cs`): after the space centre stage a real
  mouse click (pushed into the viewport, as a player's click arrives) on Kerbal Changelog's rail button opens its window
  (`changelogOpenAfterFirstRailClick`); a second real click closes it (`changelogOpenAfterSecondRailClick` false). Pictures
  `changelog-toggle-open.png` and `changelog-toggle-closed.png`.
- Harness, `editor-part-mods -mods-menu-tab` (`EditorCheck.MechJebTab.cs`): the rail shows no MechJeb tile (`railMechJebButton` "none"), and the
  provider still lists the button. This replaces the check that clicked the tile.

## Outcome

- **Clean start (`-mods-launcher-toggle`, run3, `/c/tmp/p2053-runs/run3`, the standard list, KSP-modtest):** no programmatic press before the
  clicks. `openAtStart` true (the mod opens its window when the hub starts), `openAfterFirstRealClick` true, `openAfterSecondRealClick` false, passed.
  `pressLog` (from `ToolbarPressLog`): press 1 `branch open` (isOn false, flag false, window open, shownOn false; after: flag true, shownOn true);
  press 2 `branch close` (before: flag true, windowOpen true, shownOn true; after: flag false, windowOpen false). The pictures
  `changelog-toggle-open.png` (window open, rail button lit) and `changelog-toggle-closed.png` (window gone, button off) were read and match.
- **Earlier failure (`-mods-button-lifecycle`, run2):** two programmatic presses (`ModButtonStage`) ran before the real clicks. The first real click
  did not open the window and the second did. The clean run above does not reproduce that ordering; the lifecycle run's `ModButtonStage` leaves
  state the real clicks then see, and that is not yet traced. The lifecycle check still fails for this reason, and it is not claimed as fixed.
- **Menu tab (`-mods-menu-tab`, run7):** passed. The rail draws no MechJeb tile (`railMechJebButton` "none"), the provider still lists the button
  (`providerListsMechJebButton` true), and MechJeb's own tab still opens its menu (`menu-rail-after.png`, read). Run 4 and run 6 failed only because
  the check itself was wrong: a nullable tuple from `rail?.ExternalButtons.FirstOrDefault` has `HasValue` true when the list is empty, so the check
  read a drawn tile that was not there. Counting the matching entries fixed it.
- **Rail count check** (`-mods-button-lifecycle`, flight and each scene): counts shown buttons, excluding `ExternalToolbarRail.Hidden`.
- **Builds:** `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`, 0 warnings, 0 errors.
- **Quick tier** (`--filter "Tier!=Install&Tier!=Slow"`): ModHost 515 passed, 8 skipped; Data 1389 passed; Sim 6225 passed, 1 skipped; 0 failed.
- **Known limit:** the KSP-modtest install has no `PartDatabase.cfg`, so the run logs "most parts will have no drag data". That is the owner's install,
  not this plan.
