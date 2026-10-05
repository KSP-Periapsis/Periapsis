# 073-coherent-ui.md — One look and one set of rules for every screen

**Status:** PLANNED (2026-10-04). Three sub-plans delivered in order, each with its own gate:
**073a foundation** (theme, widget kit, input gate), **073b windows** (the part-window UX as a shared component,
the IMGUI panels ported to it), **073c sweep** (every remaining surface onto the theme). One branch per
sub-plan (`073a-ui-foundation`, `073b-ui-windows`, `073c-ui-sweep`).

## Goal

Every screen (start menu, space centre, editor, flight) looks and behaves like one product, with the part
windows from plan 072a as the reference. In particular:

- one palette, one type scale, one spacing unit, one panel and button look;
- every floating window has the same title bar: title on the left, then pin ●, then ×, and is dragged by its title;
- the same rules everywhere: a click outside closes unpinned windows, a pinned window stays, × always
  closes, and **Escape opens the pause menu and does nothing else** (from the 072a review);
- a click that lands on any UI never also reaches the world (no picking a part through a button, no camera
  drag starting on a panel);
- nothing overlaps by accident: one documented layer order and screen regions per mode.

No new features. Behaviour that players rely on (keys, what each panel shows) stays the same except where
this plan says otherwise.

## Problem (what exists today)

Surveyed 2026-10-04 (33 files draw player-facing UI):

- **Two UI technologies.** 29 surfaces are uGUI canvases with TextMeshPro. Four are IMGUI (`OnGUI`):
  `Parts/PartActionWindows.cs`, `Crew/CrewPanel.cs`, `VesselEditor/EditorCrewUI.cs` and the debug overlay
  `DebugOverlay.cs`. IMGUI draws on top of every canvas, so it ignores sort order. Part windows stay visible and
  clickable over the pause menu. The EventSystem cannot see IMGUI, so canvases cannot tell when the pointer is
  over one.
- **No shared theme.** Every file hardcodes `new Color(...)`. Panel backgrounds range from 0.08 to 0.25 grey
  with alpha 0.85 to 0.95. Accents differ: amber `(1,0.72,0.1)` in `HeatIndicator`, `(1,0.8,0.3)` in
  `SettingsPaneUI` and `ManoeuvreDeltaVPanel`, `(1,0.85,0.4)` in `SpaceCenterUI`. "On" green `(0.2,0.5,0.32)` is
  repeated in `EditorToolStrip` and `SymmetryToolbar`. The IMGUI panels use Unity's default skin.
- **Font sizes 10 to 32 with no scale.** Flight uses 10–12, the editor 13–16, the start menu 14–32.
- **Two reference resolutions.** Flight, the space centre and the menus use a 1280×720 `CanvasScaler`. The
  editor uses 1920×1080, so the same font size renders about 1.5× smaller in the editor.
- **Duplicated widget code.** `CreateButton`, `CreateText`, `CreateLabel`, `CreatePanel` and a cached
  `DefaultButtonSprite` are copied across about 12 files (`StartMenuUI`, `SettingsUI`, `PathPickerUI`,
  `SettingsPaneUI`, `EditorToolStrip`, `SymmetryToolbar`, `PartCatalogueUI`, `SpaceCenterUI`, …), each with its
  own small differences.
- **Window behaviour differs per surface.**
  - Part windows: title bar with pin and ×, click-away closing, draggable.
  - `CraftPickerUI`: a modal that Escape closes.
  - `EditorCrewUI`: a "Crew ▲/▼" toggle button.
  - `CrewPanel`: always on, with no title or close button.
  - `StartMenuUI` and `SettingsUI`: confirm dialogs as `SetActive` panels.
- **Escape has three ad-hoc consumers.** `CraftPickerUI.EscapeConsumedFrame`,
  `ManoeuvreNodeInteraction.ConsumeEscape()` and `SettingsPaneUI` each set a static frame-number flag that
  `SettingsUI` polls, so that one key press does not both close something and open the pause menu.
- **Click-through.** Only `ManoeuvreNodeInteraction`, `SpaceCenter/InteractiveMarker`, `EditorOrbitCamera` and
  `PlacementController` check `EventSystem.IsPointerOverGameObject`. Part picking (072a) and the flight camera
  do not, so a right-click on a HUD button can open a part window behind it, and a left-click on any HUD button
  closes unpinned part windows.
- **Sort-order clashes.**
  - `EditorStagingUI` and `EditorToolStrip` are both 102.
  - `EditorSaveLoadUI` and `SymmetryToolbar` are both 101.
  - `PartCatalogueUI` and `SettingsPaneUI` are both 100.
  - In flight, `HeatIndicator` (149) and `FlightMessage` (150) share the same top-centre strip.

## Solution

### Decisions taken here (our choices, `[H]`, easy to revisit)

1. **uGUI everywhere for player-facing UI.** The IMGUI surfaces are ported to uGUI so that sort order, Escape
   and pointer-over-UI work the same for everything. `DebugOverlay` stays IMGUI: it is a developer tool,
   switched off for players, and exempt from the theme.
2. **The 072a part window is the reference look.** Dark translucent panel, bold title, pin ● and ×, thin
   resource bars, compact 12 px body text.
3. **One reference resolution: 1920×1080** with `matchWidthOrHeight = 0.5` for every canvas. The flight and menu
   canvases move from 1280×720 and have their sizes scaled by 1.5 in the same change, so nothing changes size
   on screen during 073a. Size changes come only in 073c, deliberately, from the type scale.
4. **Escape opens and closes the pause menu, nothing else.** Closing a modal such as the craft picker is done with
   its × or Cancel. The three frame-number flags are deleted. The one exception is cancelling an in-progress
   manoeuvre-node drag (plan 033): that is an "undo this gesture", not closing a window. The open question
   below asks the owner to confirm.

### 073a — foundation (no visible change intended)

1. **`UiTheme`** (static, `unity/Assets/Periapsis/Scripts/Ui/UiTheme.cs`) holds named tokens, not raw
   colours:
   - Surfaces: `PanelBg`, `PanelBgStrong` (modals), `TitleBar`, `Divider`.
   - Text: `Text`, `TextDim`, `TextDisabled`.
   - Accents: `Accent`, `AccentOn` (toggled on), `Warning` (amber), `Danger` (red), `Good` (bar green).
   - Type scale: `FontSmall 11`, `FontBody 13`, `FontTitle 14`, `FontHeading 18`, `FontDisplay 32` (at
     1920×1080).
   - Spacing unit `Pad = 6` and multiples; `TitleBarHeight = 26`; `CornerRadius`, if used.

   Values are taken from the most common current values (listed in the task doc). Every token is public and
   doc-commented `[H]`.
2. **`UiKit`** (static factory, `Ui/UiKit.cs`) for uGUI: `Canvas(name, layer)`, `Panel`, `Label`, `Button`
   (idle/hover/pressed/disabled tints from the theme), `Toggle`, `Bar` (fill fraction plus label),
   `Divider`, `ScrollList`. It replaces the duplicated `CreateButton` / `CreateText` / `CreateLabel` /
   `CreatePanel` / `DefaultButtonSprite`. In 073a it is only introduced, and two simple surfaces are moved onto
   it to prove it (`SpaceCenterUI`, `EditorLaunchUI`).
3. **`UiLayers`**: one documented sort order for all canvases, one constant each, with gaps:
   - `World markers 10`
   - `HUD 30`
   - `HUD overlays 40`
   - `Windows 60`
   - `Editor panels 100–104` (each distinct)
   - `Toasts 150`
   - `Modal 200`
   - `Pause menu 300`
   - `Loading 400`

   Every `canvas.sortingOrder = <literal>` becomes a `UiLayers` constant, which fixes the three clashes.
4. **`UiInput`**, the input gate, one service:
   - `PointerOverUi`: the EventSystem check, plus the rectangles of any IMGUI still on screen during the
     migration.
   - `WorldClickAllowed()`: used by part picking, the flight camera drag start, and the space-centre
     and editor world clicks.
   - `EscapePressedThisFrame`: read only by `SettingsUI`.

   The three `EscapeConsumedFrame` mechanisms are removed or reduced to the drag-cancel exception (decision 4).

### 073b — windows

1. **`UiWindow`** component (`Ui/UiWindow.cs`), the 072a behaviour as a reusable uGUI widget:
   - title bar with title, optional pin ●, ×, and drag by the title;
   - optional world anchor that it follows until dragged ("detached");
   - click outside closes it when unpinned, through `UiInput` so a click on another UI element counts as
     "outside" but never reaches the world;
   - × always closes;
   - when it opens, it steps down past any open window it would cover;
   - it is clamped to the screen;
   - content is a vertical layout the owner fills with `UiKit` widgets.

   Options per window: `Pinnable`, `CloseOnClickAway`, `Draggable`, `Anchor`. A **window manager**
   (`UiWindows`) owns the open set, the cap per kind, stagger, and click-away handling.
2. **Port to `UiWindow`:**
   - `PartActionWindows`: same behaviour as today (cap 4, 5 Hz refresh, toggle on right-click of an
     unpinned window's part; a pinned window stays). Keep the harness seams (`ToggleWindowAt`, `HandleClick`,
     `SetPinned`, `DescribeWindows`), now backed by `UiWindows`.
   - `CrewPanel`: becomes a small docked, non-closable panel (it is status, not a popup) in the bottom-left
     flight region, with the same title-bar look and no pin or ×.
   - `EditorCrewUI`: the "Crew" toggle becomes a tool-strip button that opens a pinnable `UiWindow`.
   - `CraftPickerUI`: a modal `UiWindow` with × and Cancel. Escape no longer closes it (decision 4).
3. **Docked panels** (HUD strip, staging, catalogue, symmetry, tool strip) are not windows. They get a
   matching look (`UiKit.Panel` with an optional title bar and no pin or ×), so the title-bar shape is the same
   wherever a title appears.

### 073c — sweep

1. Move every remaining surface onto `UiTheme` and `UiKit`:
   - flight: `FlightHud`, `FlightMessage`, `HeatIndicator`, `ManoeuvreDeltaVPanel`,
     `ManoeuvreNodeInteraction`'s menu, and the docking buttons in `DemoFreePlayHost`;
   - menus: `StartMenuUI`, `SettingsUI`, `SettingsPaneUI`, `PathPickerUI`, `LoadingSceneManager`;
   - editor: `EditorToolStrip`, `SymmetryToolbar`, `EditorStagingUI`, `PartCatalogueUI`, `EditorSaveLoadUI`.

   Delete the local helper copies.
2. **Screen regions per mode**, documented in the plan outcome and enforced by the audit below. Flight:
   - top-left: messages and heat, moved off the top-centre strip they share with the debug text;
   - bottom-centre: HUD strip;
   - bottom-left: crew;
   - right: navball and assist;
   - free area: part windows.

   The editor keeps its current layout.
3. **Type-scale pass.** Font sizes come from the scale only. The editor's text grows to match flight (the one
   intended visible size change).
4. **`FlightMessage` and `HeatIndicator`** become one toast stack (`UiToasts`), so a heat warning and a
   quicksave message never draw over each other.

## File Changes Summary

| File | Change | Sub-plan |
|------|--------|----------|
| `unity/Assets/Periapsis/Scripts/Ui/UiTheme.cs` | New: tokens | a |
| `Ui/UiKit.cs` | New: widget factory | a |
| `Ui/UiLayers.cs` | New: sort orders | a |
| `Ui/UiInput.cs` | New: pointer-over-UI, world-click gate, Escape | a |
| `SettingsUI.cs`, `SettingsPaneUI.cs`, `SpaceCenter/CraftPickerUI.cs`, `ManoeuvreNodeInteraction.cs`, `ManoeuvreDeltaVPanel.cs` | Escape via `UiInput`; frame flags removed | a |
| Every file setting `canvas.sortingOrder` (15 files) | `UiLayers` constant; reference resolution 1920×1080 | a |
| `SpaceCenter/SpaceCenterUI.cs`, `VesselEditor/EditorLaunchUI.cs` | First users of `UiKit` | a |
| `Parts/PartActionWindows.cs` | Picking via `UiInput.WorldClickAllowed` | a |
| `Ui/UiWindow.cs`, `Ui/UiWindows.cs` | New: window component and manager | b |
| `Parts/PartActionWindows.cs`, `Crew/CrewPanel.cs`, `VesselEditor/EditorCrewUI.cs`, `SpaceCenter/CraftPickerUI.cs` | Ported to uGUI windows / docked panel | b |
| `Ui/UiToasts.cs` | New: toast stack replacing the two top-centre strips | c |
| Remaining UI files (listed in 073c §1) | Theme + kit; local helpers deleted | c |
| `PeriapsisHarness.cs` | `DescribeUi`, `UiAudit`, `CaptureMode` (below) | a, extended in b and c |
| `docs/plans/known-bugs.md` | Anything found and deferred | any |

## Implementation Order

1. 073a: `UiTheme`, `UiLayers`, `UiInput`, then `UiKit`. Swap sort orders and the reference resolution with sizes
   scaled (no visual change). Move Escape to `UiInput`. Gate world clicks. Move two small surfaces onto the kit.
   Harness audit and captures.
2. 073b: `UiWindow` and `UiWindows`. Port the part windows first (they define the behaviour), then crew, editor
   crew, craft picker. Docked-panel title bars.
3. 073c: surface by surface, one commit-sized step each. Toasts. Type scale. Regions. Delete helpers.

## Verification

All live checks go through `PeriapsisHarness` and the Unity MCP. None are handed back to the owner.

- **Harness additions:**
  - `DescribeUi()`: every active canvas and IMGUI surface, with mode, sort order, screen rect, and whether it
    is a window or docked.
  - `UiAudit()`, reported with denominators:
    - every `Graphic` colour not equal to a `UiTheme` token, e.g. "3 of 412 graphics off-theme";
    - every TMP font size not on the scale;
    - duplicate sort orders;
    - rectangles overlapping between surfaces that are not meant to overlap.
  - `CaptureMode(mode)`: a game-view screenshot per mode (start menu, space centre, editor, flight) into the
    scratch folder, to compare before and after.
  - `ClickAt` / `PressEscape` that go through `UiInput`.
- **073a gate:**
  - zero duplicate sort orders;
  - before/after captures of all four modes are pixel-identical apart from the two moved surfaces;
  - Escape opens the pause menu with a part window open, the craft picker open, and in the editor;
  - a right-click on a HUD button opens no part window;
  - a left-click on a HUD button does not close part windows.
- **073b gate:**
  - every 072a window behaviour re-measured with the harness: open, toggle, pin keeps it open, click-away
    closes unpinned, follows its part, closes when the part leaves, stagger;
  - part windows draw under the pause menu, and no click reaches them while it is open;
  - crew EVA from the docked crew panel still works;
  - the editor crew window opens, pins and closes;
  - the craft picker closes on × and Cancel only.
- **073c gate:**
  - `UiAudit` reports 0 off-theme colours and 0 off-scale font sizes outside `DebugOverlay`, and 0 unintended
    overlaps;
  - captures of all four modes reviewed side by side;
  - the full sim suite green (no sim change expected);
  - EVA, staging, docking and editor-launch harness scenarios unchanged.

## Risk / Trade-offs

- **Size of 073c.** About 20 files, several of them large (`SettingsPaneUI` has 3,029 lines, `FlightHud` 1,432).
  Each surface is a separate step with its own capture, so a regression is local. Delegated implementation must
  not refactor behaviour while restyling.
- **Reference-resolution switch.** Scaling every hardcoded size by 1.5 is mechanical but easy to miss once;
  the pixel-identical capture check in 073a is the guard.
- **IMGUI → uGUI port of the part windows** rewrites code that was just accepted. The harness seams and the
  072a checks are re-run unchanged against the new implementation.
- **Escape change for the craft picker** is a behaviour change players may notice. See the open question.
- Not in scope: controller/keyboard navigation of menus, localisation of UI strings, UI scale setting (Future).

## Open questions for the owner

1. **Escape in modals.** Should the craft picker (and any other modal dialog) also ignore Escape, so that
   Escape always means "pause menu"? Recommended: yes, for one rule everywhere. Cancelling a manoeuvre-node
   drag stays on Escape either way.
2. **Editor text size.** Grow the editor's text to the shared scale (recommended), or keep the editor smaller
   on purpose?

## Future

1. A player "UI scale" setting, which the single reference resolution makes a one-line change.
2. Keyboard and controller navigation of menus and windows.
