# 2033: uGUI mod windows: beside their toolbar button, title inside the panel, captions not cut

**Status:** on the branch `2033-ugui-window-polish` (from `origin/experimental-native-modssupport`), committed on the branch, not pushed.
**Area:** the canvas stand-in's window placement and layout (`modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`), the toolbar button's anchors
(`modhost/Stubs/Assembly-CSharp/Toolbar.cs`), the provider (`modhost/Runtime/NativeModuleProvider.cs`), the head's rail (`godot/Scripts/Ui/ToolRail.cs`),
the mod-window harness (`godot/Scripts/Harness/Editor/EditorCheck.ModWindows.cs`).

## Goal

Three faults in SystemHeat's toolbar window (the uGUI canvas window its button opens in the editor), each for every mod:

1. The window opened at the top left, over the editor's title bar.
2. Its title, "Heat Management", drew outside the panel, to the right of it.
3. A toggle's caption was cut: "Show Overla".

## Causes (measured)

1. **The window's place.** SystemHeat moves its toolbar root to the button's anchor (`GetAnchorUR` in the editor, `GetAnchorUL` in a flight; modil on
   `SystemHeat.dll`: `SystemHeatUI::Update` calls `ToolbarPanel::SetToolbarPosition(GetAnchorUR())`). The stand-in's `GetAnchor*` returned a fixed
   (1860, 1020), the old guess for a 1,920 x 1,080 screen. On the head's 1,152 x 648 screen that point is off the screen, so the window was clamped to
   the top left. The panel's own offset (1,180 left and 810 up from the anchor, from the prefab) is not on the screen either, so the clamp decides.
   Dynamic Battery Storage also places its window by its button (`GetAnchorUL`/`GetAnchorUR`, modil), and had the same fixed anchor.
   The recorder also stored a root's place on its first pass, before the mod gave it the anchor, so a later anchor could not move it.
2. **The title.** The prefab puts `PanelTitleText` at x 207 (anchor left, pivot left) in `PanelTitle`, a 200-wide strip (the layout group forces its
   width, `childControlWidth` and `childForceExpandWidth`). The other headers ("Overview", "Vessel Situation", "Settings") sit at x 7. The prefab has no
   `Mask` or `RectMask2D` on the panel or the strip, so nothing clips the title and it drew 7 past the strip. Probe: `Heat Management` at 207, 142 wide.
3. **The caption.** A toggle's caption is drawn in the toggle's own rectangle (the head clips a caption to its element's width, 18 in from the box).
   The prefab's toggle is 100 wide, so "Show Overlay" at 14 was cut at "Show Overla". Buttons and toggles also drew at the head's default 12 point; the
   prefab's 14 was not used, so the drawn size and any measure disagreed.

## Change

- **Anchors report the rail's button** (`Toolbar.cs`): `GetAnchorUL`/`GetAnchorUR` return the corner of the button's rectangle on the head's screen
  (canvas units, y up). The head reports each rail button's rectangle (`ToolRail.ReportExternalRects`, called from `ExternalGuiLayer._Process` and
  `ExternalSceneHost._Process`, sent only when a rectangle changed) through `NativeModuleProvider.SetToolbarButtonRects`. Before the head has reported a
  button, the old guess stays.
- **A root anchored to its button sits beside it** (`CanvasUiRecorder.Window`): a root whose position is an anchor a button gave out is placed on every
  pass, left of the button with its top at the button's top, kept on the screen (`BesideButton`). The mod's own offset from its anchor is not used for
  such a window. A player's drag (`GuiRecorder.TakeMove`) ends that placement: the root is then kept where the player put it (`MovedByPlayer`).
- **A root first shown at the top left is centred** (`CanvasUiRecorder.Window`): a root the mod did not anchor, whose place is within
  `GuiRecorder.TopLeftMargin` (10) of the top-left corner on its first pass, is centred, as an IMGUI window is (plan 2022). The place a root keeps is the
  one it has after that.
- **A text that starts past its parent's right edge is drawn inside the parent** (`CanvasUiRecorder.WithinParentEdge`): the title's 207 is taken as
  200 + 7, the header offset the other labels use, and its width runs to the strip's right edge. [H: the prefab's own numbers put it 7 past the strip,
  and Unity would draw it there too; this follows the intent of the other headers. If the original shows the title past its strip, revert this rule.]
- **A button's or toggle's caption is drawn at its prefab size, and the element is as wide as the caption measured by the head's font**
  (`CanvasUiRecorder.CaptionWidth`): `FontSize` is the caption's own size (14 for "Show Overlay"), not the head's default 12, and the width is at least the
  caption (plus 18 for a toggle's box) plus 8. The head measures with its own font (`NativeModuleProvider.TextMeasure`, set since plan 1789).
- **Harness** (`EditorCheck.ModWindows.cs`, `-harness editor-part-mods -mods-ugui-panels`): each canvas window the toolbar buttons open is checked
  (`CheckCanvasWindow`, failures in `uguiProblems`, the check fails if any): inside the screen; not over the editor's top bar (`TopBarBottom`: the bottom
  of the bar's visible children); every label, button and toggle caption measures no wider than its drawn rectangle (the head's measure, a toggle's box
  included); every label inside the window's width. The existing SystemHeat checks (width and height against its content) are unchanged.

## Tests

- `ModBundleTests.System_heat_window_is_as_big_as_its_panel`: the title lies inside the window (`title.X + title.Width <= window.Width`); the toggle
  "Show Overlay" is at least its caption plus the box wide.
- `ModBundleTests.System_heat_window_opens_beside_its_toolbar_button` (new): the head reports the button at x 1000 to 1052, top 355 (screen 1,920 x 1,080
  in the tests); the window's right edge is at 1000 (+-1) and its top at 355 (+-1).
- Passed: `ModBundleTests` 8 of 8; the combined run of `CanvasLayoutTests`, `CanvasUiTests`, `GuiLayoutSizingTests`, `GuiWindowCentreTests` and
  `ModBundleTests`: 41 passed, 2 failed (`GuiLayoutSizingTests`' two label tests, the order-dependence plan 2026 recorded under "Not done");
  `GuiLayoutSizingTests` alone: 12 of 12.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,377 passed; Sim 6,222 passed (1 skipped); ModHost native 470
  passed (8 skipped); 0 failed.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Measured (`-harness editor-part-mods -mods-ugui-panels`, the full 60-entry list of `modhost/README.md`, `KSP-modtest` read only, `PERIAPSIS_MODHOST_NATIVE=1`,
`--resolution 1152x648`, `--max-fps 30`, `--audio-driver Dummy`)

| | before (owner's picture, plan 2026 state) | after (`harness-editor-part-mods.json`, `passed: true`) |
|---|---|---|
| SystemHeat window | top left (0, 0), over the title bar | beside the rail button: top 253, left edge about 872 (read from the picture), `uguiProblems` empty |
| SystemHeat title "Heat Management" | at x 207, 142 wide: past the 200 strip | at x 7 in the strip, its text inside the panel |
| SystemHeat toggle "Show Overlay" | cut at "Show Overla" | whole, the toggle widened to its caption |
| SystemHeat panel vs content | 200 x 371 vs 207 x 374 | 200 x 371 vs 207 x 374 (unchanged) |
| Dynamic Battery Storage window | not measured before | beside its button, top 145, 320 x 377 vs content 310 x 380 |

Pictures: before `ugui-systemheat-before.png` (the owner's picture, copied to the session scratchpad), after `ugui-systemheat-2033-after.png` (also in the
scratchpad). Harness `modExceptions` 12 in the after run (x10 `PQSManager.PQSWrapper.Update` `MissingMethodException`, x1 `AggregateException`, x1 NRE in
`Kopernicus.UI.ToolbarButton.OnDestroy`); plan 2026 recorded 1 on the older base. Not compared with the base this branch starts from; no window code is
in those groups.

## Not done / open

- The first-show centring of an unanchored canvas window is in code and in the rule above, but no scenario measures it: both mods that open canvas
  windows here (SystemHeat, Dynamic Battery Storage) place their windows by their buttons.
- Button captions grow their element. A button in a row of a layout group can now overlap its neighbour; the harness's sibling-overlap check is not
  run on canvas windows.
- The title rule (`WithinParentEdge`) is a hypothesis about the prefab's intent (see Change).
- Canvas buttons and toggles now draw at their prefab font size (14 for these), not the head's 12. This changes every canvas button, not only SystemHeat's.
- `GuiLayoutSizingTests`' two label tests fail when run after `ModBundleTests` in one process (plan 2026's open item, untouched).
