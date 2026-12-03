# Plan 2063: MechJeb windows open on launch

**Status:** diagnosed, fix not yet made. Branch `2063-mechjeb-launch-windows` from `origin/experimental-native-modssupport` (32f59f80). Not committed, not pushed.

## Problem

Launching a craft with the full mod list (`PERIAPSIS_MODHOST_NATIVE_MODS`, the standard list in `modhost/README.md`) opens a crowd of windows. The owner
believes MechJeb opens them. Before picture: `C:/tmp/p2063-runs/before/out/harness-pad-idle.png` (run folder `C:/tmp/p2063-runs/before`).

## Findings (measured)

1. **Which windows.** The `pad-idle` report now carries `externalWindows` (the external GUI windows the host holds at the report, added in
   `godot/Scripts/Harness/Harness.cs`, `ExternalWindowRows`). With the standard list: MechJeb's `Ascent Guidance`, `Ascent Settings`, `Orbit Info`,
   `Delta-V Stats` (plus MechJeb's screen layer with the menu tab), and Kerbal Engineer's `DisplayStack` and two `SectionWindow`s.
   The KER windows are its own readouts (plan 2056 item A), not part of this bug.
2. **Why MechJeb draws them.** MechJeb's windows are drawn when its saved `enabledFlight` is True. The install's
   `GameData/MechJeb2/Plugins/PluginData/MechJeb2/mechjeb_settings_global.cfg` (mtime 14:12, 26 Nov) has `enabledFlight = True` for exactly those four windows.
3. **Defaults are closed.** The same file with every `enabledFlight` key renamed (so absent) opens no MechJeb window
   (`C:/tmp/p2063-runs/absent/out/harness-pad-idle.json`). With every `enabledFlight` set to False, none opens either
   (`C:/tmp/p2063-runs/seedfalse/out/harness-pad-idle.json`). So no stand-in default returns True.
4. **Our host does not persist a close.** `NativeModuleProvider.GuiClose` (modhost/Runtime/NativeModuleProvider.cs, ~line 4142) presses the window's rail
   button when it has one. A MechJeb window has none (`ToolbarKeyForWindow` finds no button of its namespace), so the close only goes into
   `_hiddenWindows`. The mod's own flag stays True, so the quit save writes `enabledFlight = True` again and the window opens on the next launch.
   This is the mechanism that matches the owner's report: windows closed in one session come back on the next launch. Plan 2036 says a window with no
   button "is hidden until the mod shows it again", which is the gap.
5. **Who wrote the True values.** Harness runs are protected since plan 1925 (they never write into the install), so the 14:12 write came from a
   non-harness launch or a pre-protection run. Not established which. The harness autopilot checks (`EditorCheck.AutopilotAscent`) open Ascent
   windows, so the earlier flags may be test residue; the owner's own state cannot be told apart from it.

## Proposed fix (not done)

- In `GuiClose`, for a window with no rail button, press the mod's own control for it so the mod clears its flag (the path a player's click takes),
  then hide it. The control has to be found generically: a toggle in the same owner's window whose text is the window's title. MechJeb's menu
  shows those entries only while the menu is open, so a close with the menu shut still needs another route (open question).
- Verify: close `Orbit Info` by its X, quit, relaunch on the same `-saves`, and check the window stays closed. Before/after PNGs and the report.

## Outcome

Diagnosis complete for points 1 to 4. The fix and its relaunch check are not done. Tests not run; no build change beyond the diagnostic field
in `Harness.cs`, which is uncommitted.

## Outcome, second pass (partial)

Attempted fix, not working yet:

- `GuiRecorder` records each window's draw target (`TargetOf`, weak). `ModWindowVisibility.TurnOff` looks for the mod's shown flag (`enabled`):
  first a mod object with a text member equal to the window title or a Rect/Vector4 member equal to the window rectangle, else the target or one of
  its fields. `GuiClose` calls it for windows with no rail button. The harness closes them with `PERIAPSIS_HARNESS_CLOSE_WINDOWS=MuMech.`.
- Measured (`C:/tmp/p2063-runs/after-close4/out/harness-pad-idle.json`): every close reports `shownOff=none`. The object holding the flag is not
  reached by either search, so the flag stays True and the windows come back at the next launch. The first try (flag on the draw target) turned
  off the MechJeb core itself, and the owner-skip rule reverted that.
- Not done: the relaunch check, the menu press check, before/after PNG comparison, the quick tier, the `--no-incremental` build.
- Tests: `ModWindowVisibilityTests` (6 pass). `ModWriteOverlay` now writes a `.seed` stamp beside each seeded copy, so a mod's own save in
  the overlay is kept on the next launch (plan 2001's length rule still applies to copies with no stamp).
- Build: godot csproj 0 warnings after the last change.

Next step: dump the draw target's object graph in the harness to see where MechJeb keeps each window's flag and rectangle, then turn it off there.

## Outcome, third pass (partial)

- The object graph dump (harness `closedWindows`, `C:/tmp/p2063-runs/diag5`) shows the window's draw target is the module itself
  (`MuMech.MechJebModuleAscentMenu`), with `EnabledFlight` (property, True) and `Enabled` (True). The window's own top-right X is a button with
  empty text at the window's top right (`C:/tmp/p2063-runs/diag5`, `topButtons`): MechJeb's own close.
- `ModWindowVisibility` now looks for `EnabledFlight` first (`ShownMembers`). In `C:/tmp/p2063-runs/closeA` the close reports
  `shownOff=MuMech.MechJebModuleAscentMenu`, so the in-memory flag is set.
- But the quit save in `closeA` still writes `enabledFlight = True` for the four windows (`saves-mod-overlay/.../mechjeb_settings_global.cfg`,
  written 16:37). So either MechJeb's save reads another value, or the flag is set back on a later pass. Not yet known which.
- Not done: relaunch check, menu-open check, after PNG, quick tier, the two 0-warning builds (godot csproj builds with 0 warnings after the
  last change), commit.

## Outcome, fourth pass (route a, not working)

- Route (a) is in: on the close, a top-right text-less button of the window (MechJeb's own X, `ownClose=(361,10)` etc.) is pressed
  through `GuiInput` (a press down, then up, window-local). `C:/tmp/p2063-runs/routeA/out/harness-pad-idle.json`.
- Result: the presses are queued, but the flag stays `EnabledFlight=True` at +0.5 s and +2.0 s and the four windows are still drawn.
  So MechJeb's button did not take the press. Not diagnosed yet (candidates: the press is taken by a different pass than the one that draws the
  button; MechJeb's button needs a MouseDown in the same layout pass; the recorded element position is not the drawn one).
- Not done: the quit save check, relaunch, menu check, after PNG, quick tier, the builds, commit.

## Outcome, final

**Status: fixed.** The earlier "partial" passes above are superseded by this section.

Cause (measured): MechJeb keeps each window's visibility in its module (`EnabledFlight`, saved as `enabledFlight` in
`PluginData/MechJeb2/mechjeb_settings_global.cfg`). The window's own X is a text-less button in its top-right strip, and that X is what
turns the flag off. The head's X hid the window locally only, so the flag stayed True and the save wrote True.

Fix:
- `NativeModuleProvider.GuiClose`: a window with a text-less top-right button gets a head click on that button, `ExternalGuiInput(Click, key)`,
  the same input a head click on any button sends (`ExternalGuiLayer.Press` -> `Send(Click)`, plan 2047). The mod's own close code runs. Nothing is hidden.
  Only a window with no such button falls back to `ModWindowVisibility.TurnOff` (route b).
- The earlier press (Press down/up) did nothing: a button answers a `Click` answer, not a mouse press, so that was the missing piece.
- `ModWriteOverlay`: a `.seed` stamp beside each seeded overlay copy, so a mod's own save in the overlay survives the next launch.

Evidence (`C:/tmp/p2063-runs/`):
- `clickA/out/harness-pad-idle.json`: the four window closes are clicks; `drawn=False` for all four at +0.03 s; `EnabledFlight` goes False
  for Ascent Guidance, Orbit Info and Delta-V Stats within 2 s, with `EnabledFlight` read each step.
- `clickA/saves-mod-overlay/.../mechjeb_settings_global.cfg` at quit: `enabledFlight = False` for the four windows (AscentMenu, AscentSettingsMenu,
  and the two window editor entries). The menu's own flag (`MechJebModuleMenu`) stays True.
- `relaunchB/out/harness-pad-idle.json` (same saves folder): `externalWindows` lists no MechJeb window except the screen-level menu tab.
- `relaunchB/out/harness-pad-idle.png`: looked at. No MechJeb window; the boxes left are Kerbal Engineer's own readouts (not this plan).
- `menuC/out/harness-editor-part-mods.json` (`-mods-menu-tab`): passed. A press on MechJeb's menu entry "Docking Autopilot" turns it on (value 1)
  and its window opens (`windowsAfterEntry`).
- Before PNG: `before/out/harness-pad-idle.png`.

Not measured: Ascent Settings has a route-b close in `clickA` (`shownOff=`): its window had no text-less top button. That window stayed closed
in the relaunch, so the fallback held there too.

Tests: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1389/1389, Sim 6229 (1 skipped), modhost native 533 (8 skipped), exit 0.
`ModWindowVisibilityTests` (7) are in the modhost project. Builds: `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
