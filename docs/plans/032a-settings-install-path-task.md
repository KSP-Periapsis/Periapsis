# 032a-settings-install-path-task.md — Implementation task

Read `docs/plans/032a-settings-install-path.md` for full architectural context. Read
`docs/plans/032-settings-pane.md` for the umbrella plan.

**Two blocks.** Block 1 creates the pane scaffolding. Block 2 adds the Install Path section and
wires the start menu. Do both, stop, let the user verify in the Editor. Do not commit. Do not merge.

## Source files to read first

- `unity/Assets/Periapsis/Scripts/SettingsUI.cs` — the compact pause menu (plan 031). Copy its UI
  construction pattern (canvas, panel, `CreateButton`, `CreateText`, `DefaultButtonSprite`).
- `unity/Assets/Periapsis/Scripts/PathPickerUI.cs` — the first-run path picker. Copy its install
  path controls (browse, validate, save, clear). Note its `RefreshFromSettings()` pattern.
- `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` — the start menu. Find `OnSettings()` at ~line 741.
  This is what you'll modify.
- `unity/Assets/Periapsis/Scripts/ContentRootService.cs` — `Instance`, `Settings`, `ValidatePath()`,
  `SaveAndReload()`, `ClearAndReload()`.
- `unity/Assets/Periapsis/Scripts/FolderPicker.cs` — `OpenFolderPanel()` static method.

## Block 1 — `SettingsPaneUI.cs` scaffolding

**File:** `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` (new)

Responsibility: a compact, scrollable settings pane with section headers and a close button. No
settings content yet — just the container that 032b/032c/032d will attach sections to.

- `MonoBehaviour` in namespace `Periapsis.UnityIntegration`.
- Canvas: `ScreenSpaceOverlay`, sorting order 100, 1280×720 reference resolution (same as `SettingsUI`).
- Panel: ~450×600, centered, `Color(0.15f, 0.15f, 0.15f, 0.95f)`.
- `ScrollRect` wrapping a `VerticalLayoutGroup` content area. Padding 16, spacing 12.
- Content area has a `ContentSizeFitter` with `verticalFit = PreferredSize`.
- Close button at the bottom of the content area.
- Public methods: `Toggle()`, `Show()`, `Hide()`.
- Start hidden (`_panel.SetActive(false)`).
- Copy UI helpers (`CreatePanel`, `CreateText`, `CreateButton`, `DefaultButtonSprite`) from
  `SettingsUI.cs` — same pattern, same visual style.
- Add a `CreateSectionHeader(Transform parent, string title)` helper that creates a bold text label
  followed by a thin horizontal divider line (a `RectTransform` with `Image` component, height 1,
  full width, `Color(0.4f, 0.4f, 0.4f)`).

## Block 2 — Install Path section + start menu wiring

**File:** `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` (modify)

Add the Install Path section to the pane's content area, below a section header "Install Path".

Controls (same layout as `PathPickerUI`):
- **Path label** — `TextMeshProUGUI`, shows current path or "(demo-only)". Gray color.
- **Browse button** — calls `FolderPicker.OpenFolderPanel("Select Reference Install", currentPath)`.
  On success, populates the path input and runs validation.
- **Path input** — `TMP_InputField`, editable.
- **Validate button** — calls `ContentRootService.Instance.ValidatePath(currentPath)`.
- **Status text** — green "Valid (path)" or red error code/message.
- **Button row** — Save button (`SaveAndReload`) and Clear button (`ClearAndReload`).

State management:
- Hold references to all UI elements as private fields.
- `RefreshFromSettings()` — reads `ContentRootService.Instance.Settings.InstallPath`, updates the
  path label and input field, runs validation.
- Call `RefreshFromSettings()` in `Show()` so the pane always reflects current state when opened.

**File:** `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` (modify)

Change `OnSettings()` (~line 741):
- Find `SettingsPaneUI` via `FindFirstObjectByType<SettingsPaneUI>()` instead of `SettingsUI`.
- Call `Toggle()` on it.
- Add a private field `SettingsPaneUI _settingsPaneUI` and initialize it in `Start()`.

## Acceptance criteria

- [ ] `SettingsPaneUI.cs` exists and compiles
- [ ] Start menu Settings button opens the settings pane (not the pause menu)
- [ ] Pane is ~450×600, centered, dark background, scrollable
- [ ] "Install Path" section header is visible
- [ ] Path label shows current path or "(demo-only)"
- [ ] Browse button opens folder picker
- [ ] Path input is editable
- [ ] Validate button shows green/red status
- [ ] Save button persists the path
- [ ] Clear button resets to demo-only
- [ ] Close button hides the pane
- [ ] ESC menu in flight still opens the compact pause menu (SettingsUI unchanged)
- [ ] First-run path picker still works when no install path is configured
