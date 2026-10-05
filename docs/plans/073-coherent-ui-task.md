# 073 task — coherent UI

Read `docs/plans/073-coherent-ui.md` first. Three sub-plans, each on its own branch with its own gate:
**073a → 073b → 073c**. Do not start one before the previous is accepted.

**Rules**
- Stop before committing.
- `unity/Assets/**` is C# 9 (no file-scoped namespaces, no `with` on structs, no raw strings, no `global using`).
- No sim change is expected. If one becomes necessary, run `powershell -File unity/sync-plugins.ps1` afterwards.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. MCP `RunCommand` cannot see `Periapsis.Sim`
  types, so measurements go through harness methods. Do not hand in-Editor checks back to the owner.
- No trademarks in code, comments or UI text (docs/06).
- Stay inside this repository. Never read `unity-merged/`, `decompiled/`, `RECONSTRUCTION-NOTES.md`.
- Every token and constant is public, grouped, doc-commented `[H]` / "our choice".
- **Restyle, do not redesign.** Do not change what a panel shows or which keys it reads, except where the plan
  says so.
- Escape: only `SettingsUI` acts on it (plus the manoeuvre-drag cancel), through `UiInput`.

**Read before starting**
- The 072a reference: `unity/Assets/Periapsis/Scripts/Parts/PartActionWindows.cs` (title bar, pin, ×,
  click-away, stagger, follow, harness seams).
- `SettingsUI.cs` (pause menu, `IsPaused`, Escape polling), `SpaceCenter/CraftPickerUI.cs`
  (`EscapeConsumedFrame`), `ManoeuvreNodeInteraction.cs` (`ConsumeEscape`), `SettingsPaneUI.cs` near line 252.
- One uGUI surface with the duplicated helpers: `StartMenuUI.cs` (`CreateButton` around 1077,
  `DefaultButtonSprite` around 1060, `CreatePanel` around 389).
- `FlightHud.cs` canvas setup around line 296. `EditorToolStrip.cs` and `SymmetryToolbar.cs` for the
  1920×1080 editor canvases.

**Starting token values** (most common current values; the audit decides any change):

| Token | Value | From |
|---|---|---|
| `PanelBg` | (0.12, 0.12, 0.12, 0.92) | editor strips, launch UI |
| `PanelBgStrong` | (0.15, 0.15, 0.15, 0.95) | start menu, pause menu, craft picker |
| `TitleBar` | (0.20, 0.20, 0.20, 0.95) | HUD buttons |
| `Text` / `TextDim` / `TextDisabled` | white / (0.7, 0.7, 0.7) / (0.45, 0.45, 0.45) | |
| `Accent` | (0.55, 0.85, 1.0) | settings pane |
| `AccentOn` | (0.20, 0.50, 0.32) | tool strip, symmetry |
| `Warning` / `Danger` | (1.0, 0.72, 0.10) / (1.0, 0.25, 0.20) | heat indicator |
| `Good` (bars) | (0.30, 0.70, 0.30) | part windows |

## 073a — foundation

### Block A1 — tokens, layers, input gate
- [x] `Ui/UiTheme.cs`, `Ui/UiLayers.cs`, `Ui/UiInput.cs` as in the plan.
- [x] Every `canvas.sortingOrder = <literal>` replaced by a `UiLayers` constant; no two canvases share one.
- [x] Every `CanvasScaler` set to 1920×1080, match 0.5. Every hardcoded size and font size on the formerly
      1280×720 canvases scaled by 1.5, so nothing changes on screen.
- [x] Escape: `SettingsUI` reads `UiInput.EscapePressedThisFrame`. The `EscapeConsumedFrame` flags and
      `ConsumeEscape` are removed, except the manoeuvre-drag cancel (pending the owner's answer to open
      question 1).
- [x] World clicks gated by `UiInput.WorldClickAllowed()`: part picking and click-away (072a), flight camera
      drag start, space-centre and editor world clicks.

### Block A2 — kit
- [x] `Ui/UiKit.cs`: Canvas, Panel, Label, Button, Toggle, Bar, Divider, ScrollList, with theme tints.
- [x] `SpaceCenterUI` and `EditorLaunchUI` moved onto it; their local helpers deleted.

### Block A3 — harness
- [x] `DescribeUi()`, `UiAudit()` (with denominators), `CaptureMode(mode)`, `PressEscape()`.
- [ ] Captures of all four modes, taken **before** any A1 change and after A2.

**073a review (2026-10-04)** — found and fixed: branch did not compile (UiKit sprite type, harness
`.Name`, missing ScreenCapture module → end-of-frame ReadPixels grab); `SettingsPaneUI.ClearListeningState`
had been written as a single comment line with literal `` `r`n ``; Escape on the craft picker also opened
the pause menu (picker now consumes, `SettingsUI` yields while it is open); `SettingsUI`/`SettingsPaneUI`
and `CraftPickerUI`/`ForceVectorOverlay` shared sort orders (new `UiLayers.SettingsPane`, `CraftPicker`);
`UiInput.PointerOverUi` used `IsPointerOverGameObject` (latches with the Input System) → fresh raycast;
map-camera drag was gated every frame instead of at drag start; `matchWidthOrHeight 0.5` was missing on 12
scalers; `PressEscape` only faked consumption → real Input System key tap. Measured in Editor: Escape
toggles pause in flight both ways; Escape on the open craft picker closes it with pause still off;
0 duplicate sort orders in flight (3 canvases), space centre (4), editor (6). Known, pre-existing, left
for 073c: editor Launch/Return panel sits over the catalogue's bottom row; Crew ▼ overlaps CoM/CoT.
`CaptureMode(mode)` not written; "before" captures not taken.

**Gate 073a:**
- 0 duplicate sort orders;
- captures identical apart from the two moved surfaces;
- the Escape and click-through checks from the plan, measured and reported.

## 073b — windows

### Block B1 — component
- [x] `Ui/UiWindow.cs` and `Ui/UiWindows.cs`: title bar (title, pin ●, ×, drag), anchor-follow until detached,
      click-away for unpinned windows via `UiInput`, stagger, clamp to screen, cap per kind.

### Block B2 — ports
- [x] `PartActionWindows` on `UiWindow`. Same behaviour and harness seams; re-run every 072a check.
- [x] `CrewPanel` as a docked panel (title bar look, no pin or ×). EVA from it still works.
- [x] `EditorCrewUI`: a tool-strip button opens a pinnable window.
- [x] `CraftPickerUI`: a modal window with × and Cancel.
- [x] Docked panels get the shared title-bar look where they have a title.

**073b review (2026-10-04)** — the first implementation placed windows in top-left "GUI" coordinates on a
centre-anchored, unscaled canvas, kept the manager alive across scenes, and rebuilt the crew panel every
200 ms (an EVA click straddling a rebuild was lost). Rewritten: `UiWindow`/`UiWindows` work in canvas units on
a 1920×1080 canvas, drag via uGUI handlers, one manager per scene, separate modal canvas with scrim
(`UiLayers.ModalWindows`), windows layer raised to 120 (above the editor strips), raycasts off while paused;
part windows close outside flight (the space centre shares the scene); craft picker list height fixed;
editor Crew is a tool-strip toggle; crew panel rebuilds only when its content changes. Measured: open /
click-away / pin / stagger (no overlap: 354 vs 44+304), pause blocks part clicks ("paused"), Escape with the
picker open opens the pause menu, editor crew window opens and tracks the draft.

**Gate 073b:**
- 072a behaviours re-measured;
- part windows are under the pause menu and unclickable while it is open;
- no IMGUI left outside `DebugOverlay`.

## 073c — sweep

- [x] Each remaining surface (plan 073c §1) on theme and kit, one step each, with a before/after capture per
      step; local helpers deleted.
- [x] `UiToasts` replaces the separate `FlightMessage` and `HeatIndicator` strips.
- [x] Font sizes only from the scale; flight screen regions as in the plan.

**073c review (2026-10-04)** — delegated per area, then corrected: dialogs rebuilt on new kit pieces
(`UiKit.Dialog`, `Column`, `ButtonRow`, `InputField`, `Danger`); button images white with the colour in the
ColorBlock (the agents' doubled tint rendered editor buttons near-black); theme sized for 1920×1080 (type
scale 12/16/19/21/28/56) with area partials `UiTheme.Flight/Editor/Settings`; pause key back on the rebindable
`ui.toggle_pause` binding (073a had hard-coded Escape); editor Launch/Return moved into the top bar;
pre-existing bug fixed: `FlightHud` re-showed itself outside flight. Audit (off-theme colours / off-scale
sizes / duplicate layers): start menu 0/12, 0/7, 0; load 0/60, 0/30; settings pane Install/Cache/Graphics 0 and 0, Controls 0/418 colours and 1/253 sizes (the developer sub-heading, fixed and compiled afterwards, not re-measured); flight
0/78, 0/24, 0; EVA 0/57, 0/26; editor 0/311, 0/102, 0. Sim suite: 658/658 data, 1478/1478 sim. EVA, staging,
return-to-hub, craft picker exercised in the Editor. Left: the editor strips keep small local `AddButton`
helpers (compact, all theme-token coloured); `DebugOverlay` is still IMGUI (excluded by the plan); the
stability-hold column's position and the debug text overlapping the top-left are unchanged layout.

**073c follow-up (owner, 2026-10-04): one surface style in the kit.** Panels, windows, dialogs, title bars,
buttons, inputs and bars all take the look from `UiKit` (`Panel`/`Surface`/`Round`): half-transparent
`PanelBg`/`PanelBgStrong`, generated 9-sliced rounded corners (`UiTheme.CornerRadius`), hairline `PanelEdge`.
Surfaces built with local code got `UiKit.Surface`/`Round` at their panel and button images. Start and pause
menus use flat `UiKit.MenuItem` rows; the game title stays as display text above the start-menu panel.
Measured after: start menu 0/14, Load 0/78, flight 0/87 off-theme, 0 off-scale, 0 duplicate layers.
Not yet rounded: the flight stability-hold column and staging tiles (their own drawing code).

**Gate 073c:**
- `UiAudit`: 0 off-theme colours, 0 off-scale sizes outside `DebugOverlay`, 0 unintended overlaps;
- sim suite green;
- EVA, staging, docking and editor-launch harness scenarios unchanged;
- captures of all four modes reviewed.
