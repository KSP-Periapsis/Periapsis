# 032c-settings-graphics.md — Graphics settings

**Status: PLAN.** Companion task doc: `docs/plans/032c-settings-graphics-task.md`. Third of a
four-part series under umbrella plan `032-settings-pane.md`. Adds the Graphics section to the
settings pane. **Depends on 032a** (pane scaffolding).

## Goal

Expose runtime graphics settings: resolution, fullscreen mode, quality level, and vsync. Currently
all display configuration is compile-time only (1920×1080 borderless, Ultra quality). The player
has zero ability to change any of it.

## Problem

- Zero runtime graphics code exists. No script calls `Screen.SetResolution`, `QualitySettings.SetQualityLevel`, `Screen.fullScreen`, or similar.
- `QualitySettings.asset` defines six quality levels (Very Low → Ultra), but the player cannot switch between them.
- `ProjectSettings.asset` sets default resolution to 1920×1080, fullscreen mode to "Full Screen Window" (borderless), but these are compile-time defaults.
- No settings persistence layer exists for player preferences (only `ContentRootSettingsStore` for install path).

## Solution

### New persistence layer: `GameSettingsStore.cs`

A general-purpose JSON settings store at `%AppData%/Periapsis/settings.json`. Separate from
`ContentRootSettingsStore` (which is content-location-specific).

**Design:**
- Static class with `Load<T>()` and `Save<T>()` methods
- JSON serialized via Newtonsoft.Json (already a project dependency)
- Each settings category (graphics, controls) is a separate model class
- Missing or corrupt file → defaults

### New model: `GraphicsSettings.cs`

```
class GraphicsSettings
{
    int ResolutionWidth       // default: Screen.currentResolution.width
    int ResolutionHeight      // default: Screen.currentResolution.height
    int FullscreenMode        // 0=Windowed, 1=Fullscreen, 2=Borderless (default: 2)
    int QualityLevel          // 0-5, maps to QualitySettings.names (default: 5/Ultra)
    int VSyncCount            // 0=off, 1=on, 2=half-refresh (default: 1)
}
```

**Runtime application:**
- `GraphicsSettings.Apply()` — calls `Screen.SetResolution()`, `Screen.fullScreenMode`, `QualitySettings.SetQualityLevel()`, `QualitySettings.vSyncCount`
- Called on game start (from a bootstrap script or `StartMenuUI.Start()`)
- Called when the player changes a setting in the UI

### Graphics section in `SettingsPaneUI.cs`

Add a new section below Cache with:

- **Resolution dropdown** — populated from `Screen.resolutions` (deduplicated, sorted by width then height). Shows "WIDTHxHEIGHT". On change, calls `Screen.SetResolution()` and shows a 5-second "Revert if unreadable" prompt.
- **Fullscreen mode dropdown** — Windowed / Fullscreen / Borderless. On change, sets `Screen.fullScreenMode`.
- **Quality level dropdown** — populated from `QualitySettings.names`. On change, calls `QualitySettings.SetQualityLevel()`.
- **VSync dropdown** — Off / On / Half Refresh. On change, sets `QualitySettings.vSyncCount`.
- **Apply button** — saves settings to disk via `GameSettingsStore.Save()`

### Resolution change safety

Changing resolution can make the game unreadable if the display doesn't support it. Show a prompt:
"Resolution changed. Click Revert if the screen is unreadable." with a 5-second countdown. If the
player doesn't click Revert, the change is confirmed and saved.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Settings/GameSettingsStore.cs` | New | General-purpose JSON settings persistence |
| `data/Settings/GraphicsSettings.cs` | New | Graphics settings model and `Apply()` method |
| `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` | Modify | Add Graphics section |
| `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` | Modify | Apply graphics settings on start (if not already applied) |

## Implementation Order

1. Create `GameSettingsStore.cs` (load/save JSON from `%AppData%/Periapsis/settings.json`)
2. Create `GraphicsSettings.cs` (model + `Apply()`)
3. Add Graphics section to `SettingsPaneUI.cs` (dropdowns + apply button)
4. Add resolution change safety prompt (5-second revert countdown)
5. Apply graphics settings on game start
6. Verify in Editor

## Verification

- Graphics section is visible below Cache in the settings pane
- Resolution dropdown lists available resolutions
- Changing resolution applies immediately and shows revert prompt
- Fullscreen mode dropdown switches between Windowed/Fullscreen/Borderless
- Quality level dropdown changes rendering quality (shadows, AA, etc.)
- VSync dropdown toggles vsync
- Settings persist across sessions (close and reopen the game)
- Graphics settings are applied on game start (before the start menu appears)
- Revert prompt works: if the player doesn't click Revert within 5 seconds, the change is confirmed

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Resolution change can make the game unreadable | Medium | 5-second revert prompt with countdown. If the player can't see the prompt, they can Alt+F4 and the setting won't be saved (only confirmed changes are persisted). |
| Quality level change may cause frame rate drops | Low | Player can always change it back. No safety prompt needed — the change is immediate and reversible. |
| `Screen.resolutions` may include duplicates or unsupported modes | Low | Deduplicate by (width, height) and sort. Filter out refresh rate variants — show only unique resolutions. |
| Graphics settings applied before start menu may conflict with loading scene | Low | Apply in `StartMenuUI.Start()`, not in a bootstrap. The loading scene has already completed by then. |

## Future Enhancements

1. **Texture quality** — separate from quality level, could allow high quality with lower textures
2. **Shadow distance** — configurable shadow draw distance
3. **Anti-aliasing** — MSAA level selection (currently tied to quality level)
4. **HDR / color space** — currently Gamma, could expose Linear option
5. **UI scale** — canvas scaler reference resolution is hardcoded to 1280×720
