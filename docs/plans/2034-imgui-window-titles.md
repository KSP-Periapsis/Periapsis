# 2034: IMGUI mod windows keep their content below the title; the error box shows every option; the mod-visible install path

**Branch:** `2034-imgui-window-titles` (from `origin/experimental-native-modssupport`, c5a4163e). Not pushed.

## Problem

Owner's review of the mod windows (`review.md`, build c5a4163e, the full mod list, plan 2010 to 2032 in place):

1. A GUILayout window's title is drawn over its first content row: MechJeb's "Ascent Settings" over "Prevent engine overheats", "Orbit Info"
   over "Orbital speed", "Delta-V Stats" over "Include cosine losses", and the MechJeb menu's "MechJeb 2.15.4" over "Aircraft Approach & Autoland".
2. KSPe's error box ("Houston, we have a Problem!"): the message's last lines ran under the OK button, and the box mentions Cancel but shows only OK.
3. The error box names `C:\tmp\...\saves-mod-overlay` as the game's folder.

## Causes

1. **Content under the title.** MechJeb's windows use its own skins (`MuMech.GuiUtils.CopyTransparentSkin`, `CopyCompactSkin`), which set the window
   style's padding to 5 on every side (IL: `RectOffset(5,5,5,5)`). The stand-in started a GUILayout window's content at the style's padding top, so
   the first row sat at y 5 to 6 under the 20 px title the head draws (`ExternalGuiLayer.Redraw`, title baseline at 15). The default skin's window
   has a top padding of 20, so only the mod skins were affected.
2. **Cancel missing and text under OK. Two causes.**
   - Cancel is not shown because the harness called KSPe's `ShowStopperErrorBox.Show(string, string, Action)` with a null action. KSPe's
     `MessageBox.WindowFunc` draws Cancel only in its branch for a non-null action (`action != null`: OK invokes it, then Cancel unless `noCancel`);
     with null it draws OK alone. Every path KSPe's own callers take supplies a lambda (`<Show>b__8_0`, empty, or `Application.Quit`), so the
     real game's box shows both. The harness, not the stand-in, produced the missing Cancel. (Confirmed in the JSON: `errorElements` holds only
     the scroll view, the label and OK.)
   - The text ran under OK because the stand-in's scroll view (plan 2014) took every top-level element into the scroll, buttons included. The
     message label grows to its wrapped height (plan 2014), past its original bottom, which is the top of the button row. At rest the grown text
     was drawn under OK and the scroll view ended at the frame's bottom edge (472), below the buttons.
3. **The overlay path.** KSPe's message is `KSPe.IO.Path.AppRoot`, which is `KSPUtil.ApplicationRootPath`, which the stand-in answers with
   `ModWriteOverlay.ModsRootOr(GameHooks.InstallRoot)`. When the install is protected (a harness run protects the install it is given, plan 1920; a
   player's runs never set `PERIAPSIS_MOD_CORPUS` and never protect their install), the mods' root is the run's overlay, because the mods write
   there. The player's configured install is `GameHooks.InstallRoot`, and it is what a player's run reports (`ModsRootOr` returns the install when
   the install is not protected). The overlay path shows only in a harness run. Changing the answer would send the mods' writes into the install
   of a protected run; no change was made (see Known limits).

## Change

- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`
  - `Window`: the title strip is `max(style padding top, TitleBandHeight)` (20), recorded on the window (`GuiWindow.TitleStrip`). A GUILayout
    window's layout starts at that strip, so its content is below the title. A GUI window's controls keep the rectangles the mod gave them (the
    mod placed them in the window's own coordinates, title included).
  - `FitOverflow`: a multi-line label that grows (plan 2014) leaves the controls under its original rectangle (the controls whose top is at or
    below the label's original bottom, not labels, not clipped) as a footer. The scroll view ends at the footer's top; the footer stays top-level and
    is not shifted. Without a grown label nothing changes (plan 2014's rule: the whole overflowing content scrolls).
- `sim/World/ExternalGui.cs`: `ExternalGuiWindow` gains `TitleStrip` (default 20). `modhost/Runtime/GuiWindowModels.cs` copies it and compares it.
- `godot/Scripts/Ui/ExternalGuiLayer.cs`: the title is drawn with its baseline 5 px above the strip's bottom (15 at the default 20 px strip).
- `godot/Scripts/Harness/Boot/ModWindowCheck.cs` (`-harness modwindow`):
  - the error box is shown with a no-op action (as KSPe's callers do), so Cancel is drawn;
  - checks: the box shows OK and Cancel; the message's scroll view ends above the buttons; no control of a titled window starts above its title
    strip (`titleStripProblems`, every open window); the FAR debug window gets the same title check; the error box's elements are dumped
    (`errorElements`, `errorButtons`).
- `godot/Scripts/Harness/Boot/ModWindowControls.cs`: `GuiControlChecks.TitleStripProblems`. A control that starts above the strip is a problem,
  except a button wholly inside the strip (a title bar's own button, MechJeb's close and expand). Boxes, pictures and scroll views are left out.
- `godot/Scripts/Harness/Editor/EditorCheck.MechJebTab.cs` (`-mods-menu-tab`) and `EditorCheck.ModScenes.cs` (the editor stage of
  `-mods-ugui-panels` and the mod scenes): the title-strip check over the open mod windows.
- `modhost/Tests/GuiWindowTitleStripTests.cs` (new): 5 tests. A compact-padding layout window starts below the strip; a taller padding is the
  strip; a GUI window keeps its explicit rectangles; a grown message label leaves OK and Cancel as a footer below the scroll view; a wheel answer
  scrolls the message and the footer stays put.

## Measured

Harness runs: `-harness modwindow` (the full list, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, `--audio-driver Dummy`, install
`KSP-modtest` read only, screen 1152x648), and `-harness editor-part-mods -mods-menu-tab`, fresh run folders under `C:/tmp/p2034-runs`.

| | before | after |
|---|---|---|
| error box buttons | OK | OK, Cancel |
| OK / Cancel top (window y) | 445 | 445 |
| message's scroll view bottom (window y) | 472 (below the buttons) | 445 (the buttons' top) |
| message text under the buttons at rest | yes | no (clipped at 445) |
| `modwindow` failures | none (the checks did not exist) | none |
| titled-window controls above the strip (MechJeb menu scenario, the open windows) | not counted: the check was added with the change | 0 (`titleStripProblems: []`; the 8 title-bar buttons the strict rule flagged are allowed) |
| MechJeb "Ascent Settings" first row | y 5 to 6, under the title (review picture `09`) | content starts at y 20 (strip 20) |

The before values for MechJeb are the review's pictures (same base commit c5a4163e); the after values are the harness JSON. Pictures (copied to
the session scratchpad, not committed):

- error box, before: `p2034-before-error-box.png`; after: `p2034-after-error-box.png`; scrolled: `p2034-after-error-box-scrolled.png`.
- MechJeb menu, before: `p2034-before-mechjeb-smart-ass.png` (the menu's title under "Aircraft Approach"); after: `p2034-after-mechjeb-menu.png`
  (the title "MechJeb 2.15.4" clear above the first row).
- flight, before: `p2034-before-mechjeb-flight.png`; after: `p2034-after-mechjeb-flight.png` (the "Orbit Info" and "Delta-V Stats" titles clear
  of their first rows).

All these scratchpad files are under `<scratchpad>/`.

## Tests

- `GuiWindowTitleStripTests` (new): 5 of 5 passed.
- `GuiLayoutSizingTests`, `GuiWindowCentreTests` and the new class together: 25 of 25 passed (`Periapsis.ModHost.Native.Tests`, the targeted run).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1388 passed; ModHost 475 passed, 8 skipped; Sim 6222
  passed, 1 skipped. Zero failures; the three `Passed!` lines are present.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings,
  0 errors.
- Harness: `-harness modwindow` after the change: `failures: []`, including the new checks. `-harness editor-part-mods -mods-menu-tab` after the
  change: `failures: []` in the second run (the first run failed on the title-bar buttons, which the rule now allows).

## Known limits

- **The title-bar buttons overlap the title text.** MechJeb's close and expand buttons (`E`, `C`) sit at x 10 and 25 in the strip, and the head
  draws the title from x 8, so "Delta-V Stats" is partly covered. Not changed: the head does not know where a mod puts its title-bar buttons.
- **The strip is at least 20 px, not the style's padding.** A style padding of 5 gives a 20 px strip, because the 15 px title needs its band.
  The owner's rule said "the padding top"; a 5 px strip cannot hold the title. A taller padding (30) is kept as the strip (tested).
- **The overlay path.** The error box's "Your KSP is running from" is `KSPUtil.ApplicationRootPath`. For a protected install (every harness run,
  plan 1920) it is the run's overlay, because that is where the mods write; a player's run answers the install itself. Showing the install while
  writing to the overlay would need the mods' root and the displayed root split, which is not a host-side fix this plan made. The harness's
  picture shows the overlay for that reason.
- **Footer only for a grown label.** A window whose overflowing content has no grown label scrolls all of it, buttons included (plan 2014's rule).
- A GUI window's explicit controls are not moved; a mod that places a control at y 0 to 6 in a titled GUI window is drawn under the title as before
  (the check reports it, in `titleStripProblems`).
