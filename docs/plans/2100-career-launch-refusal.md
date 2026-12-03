# Plan 2100: the launch checks run before the load, and say what failed

**Branch:** `2100-career-launch-refusal` (from `origin/main` 97fd8a28). Task doc: `2100-career-launch-refusal-task.md`. Not pushed, not merged.

**Fixes:** the known-bugs entry "Career: a launch the facility limits refuse loads, then drops the player back in the hub with no reason" (mod branch; not on `main`, so `known-bugs.md` is not edited here).

## Problem

Owner report (2026-11-29, career save): clicking the runway lists the stock craft; picking one whose mass and part count exceed the runway's (un-upgraded) limits, and which uses parts not unlocked
yet, shows the loading screen and then drops the player back in the space centre with no message. The refusal is right; it comes after the load starts and says nothing.

## Causes

- The three launch checks (locked parts, plan 407; facility limits, plan 417; funds, plan 415) lived in `Boot.LaunchFromHub`, which the craft picker calls only as the *work* of `BeginTransition`, i.e.
  behind the loading screen. Nothing checked at the pick.
- Their only output was `HubView.ShowNotice` (a few seconds of text on the hub, drawn under the loading screen, so gone when the screen lifts) and a message-log post. A refusal after the screen therefore
  looked like a silent return to the hub.
- Each check stopped the next: a craft failing both the facility limits and the locked parts only ever named one group, and as one sentence.
- The editor's Launch checks before its transition (status line note) and was not affected.

## Changes

- `sim/Career/LaunchChecks.cs` (pure): `LaunchCheckFailure` (kind, label, the craft's value, the limit, the source building and level) and `LaunchChecks.Build`, which turns the facility violations,
  the locked parts (each with the technology node that unlocks it) and the funds into one ordered list (parts, mass, size, locked parts, funds); `Summary` for the message log.
- `DemoFreePlaySession.CheckLaunchForCraftFile` (partial `Facilities`): gathers the three inputs for a craft file. A revert checks only the parts, as the hub always did.
- `godot/Scripts/Ui/LaunchCheckWindow.cs`: a `DraggablePanel` window (`UiKit.TitleBar`, `UiKit.WindowStyle`, `FitToScreen`, `CloseOnEscape`, `CareerFormat` numbers) with a Check / This craft /
  Allowed table, the source building under the limit, and Close.
- `Boot.Hub.cs`: `ShowLaunchChecks` runs the check, posts the reason to the message log and opens the window. The picker calls it in `Chosen` **before** `BeginTransition` (no loading screen, picker
  stays open to pick another craft). `LaunchFromHub` calls it too, replacing the three silent refusals: the safety net (editor launch, harness, a file that changed) now shows the window and posts the
  reason instead of returning silently.
- Strings `#PERI_lc_*` in all seven `data/Strings/*.cfg`.
- The pad and the runway share the path (one picker, `SiteBuildingOf`). The editor's Launch keeps its status-line refusals (it checks before it loads, and lists the facility limits together).

## Outcome

- Tests: `LaunchChecksTests` (3, new) and one new `Facilities417Tests` case pass (49 of 49 in the two classes); quick tier: Data 1378 passed, Sim 6211 passed (1 skipped).
- Builds: `Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
- Harness: `facilities` gained step C2 (pad picker, pick Science Jr over the fixture's pad mass: the window opens, no loading screen, nothing spawns, rows and the message-log post checked,
  `facilities-launch-check-<size>.png`). Run at 1152x648 (`-quality 0`, `--max-fps 30`, dummy audio, temp saves): every C2 check passed (window opens, no transition, nothing spawns, picker stays,
  message posted). The picture showed the first version of the window far too tall (the wrapping intro label measured at zero width, so the Close button was off screen); fixed with a minimum width
  on that label. Final picture `C:/tmp/w2100out/r3/facilities-launch-check-1152x648.png`: Mass 32.61 t against 32.56 t (the Launch Pad (level 1)) and Launch cost 15,316 against 1,000 in hand, nothing cut off.
  The run still lists three failures outside C2, in stages B and E (the editor's part-count display and refusal text, and the hub funds pill reading 225,123 instead of 123); not compared with a baseline run.
