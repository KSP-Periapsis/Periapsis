# 032a-settings-install-path.md — Settings pane scaffolding + install path section

**Status: PLAN.** Companion task doc: `docs/plans/032a-settings-install-path-task.md`. First of a
four-part series under umbrella plan `032-settings-pane.md`. Creates the settings pane scaffolding
and implements the Install Path section. **032b, 032c, 032d depend on this** — they attach their
sections to the pane created here.

## Goal

Create a dedicated settings pane reachable from the start menu's Settings button. The pane has a
scrollable layout with section headers, and the first section (Install Path) provides the controls
that plan 031 removed from the ESC menu: browse, validate, save, and clear for the KSP install path.

## Problem

- Plan 031 stripped install-path controls from `SettingsUI.cs` (now a compact pause menu).
- Those controls exist only in `PathPickerUI.cs`, which only shows on first run when no path is
  configured. Once configured, the player cannot change the install path without manual file editing.
- The start menu's Settings button opens the pause menu (`SettingsUI.Toggle()`) — wrong context.

## Solution

### New file: `SettingsPaneUI.cs`

A `MonoBehaviour` that builds a compact settings pane UI at runtime (same pattern as `SettingsUI.cs`
and `PathPickerUI.cs` — all UI is constructed in code, not from prefabs).

**Pane structure:**
- Canvas: `ScreenSpaceOverlay`, sorting order 100, 1280×720 reference resolution
- Panel: ~450×600, centered, dark background (`Color(0.15f, 0.15f, 0.15f, 0.95f)`)
- `ScrollRect` wrapping a `VerticalLayoutGroup` content area
- Section headers: bold text with a horizontal divider line beneath
- Close button at the bottom

**Public API:**
- `Toggle()` — show/hide the pane (same pattern as `SettingsUI.Toggle()`)
- `Show()` / `Hide()` — explicit open/close

### Install Path section

The first section in the pane. Reuses logic from `PathPickerUI.cs`:

- **Current path label** — shows the resolved install path, or "(demo-only)" if empty
- **Browse button** — opens `FolderPicker.OpenFolderPanel()`
- **Path input field** — `TMP_InputField` for manual editing
- **Validate button** — calls `ContentRootService.Instance.ValidatePath()`
- **Status text** — green "Valid (path)" or red error code
- **Save button** — calls `ContentRootService.Instance.SaveAndReload()`
- **Clear button** — calls `ContentRootService.Instance.ClearAndReload()`

All controls are wired to `ContentRootService.Instance`, same as `PathPickerUI.cs`.

### Start menu wiring

Modify `StartMenuUI.OnSettings()` to find and toggle `SettingsPaneUI` instead of `SettingsUI`.

### What does NOT change

- `SettingsUI.cs` — remains the compact pause menu
- `PathPickerUI.cs` — remains the first-run flow
- `ContentRootService.cs` — API unchanged

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` | New | Settings pane with scrollable layout and Install Path section |
| `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` | Modify | `OnSettings()` opens `SettingsPaneUI` instead of `SettingsUI` |

## Implementation Order

1. Create `SettingsPaneUI.cs` with pane scaffolding (canvas, panel, scroll rect, section container, close button)
2. Add Install Path section (path label, browse, input, validate, status, save, clear)
3. Wire `StartMenuUI.OnSettings()` to open the new pane
4. Verify in Editor

## Verification

- Start menu Settings button opens the settings pane (not the pause menu)
- Pane is compact (~450×600), centered, with dark background
- Install Path section shows current path or "(demo-only)"
- Browse button opens folder picker, selected path populates the input field
- Validate button shows green "Valid (path)" or red error
- Save button persists the path and reloads content roots
- Clear button resets to demo-only
- Pane is scrollable if content exceeds height
- Close button hides the pane
- ESC menu in flight still opens the compact pause menu (SettingsUI, unchanged)
- First-run path picker still works when no install path is configured

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Changing install path mid-session leaves stale in-memory state | Medium | `ContentRootService.Reload()` already resets body-texture cache and texture pool — this is the existing path, no new risk |
| Pane UI constructed in code is verbose | Low | Same pattern as all other UI in the project (`SettingsUI`, `PathPickerUI`, `StartMenuUI`) — consistency over elegance |
| `SettingsPaneUI` and `PathPickerUI` duplicate install-path logic | Low | Acceptable for now. Both are thin wrappers over `ContentRootService`. Extracting a shared component is a future refactor. |
