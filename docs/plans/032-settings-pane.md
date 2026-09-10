# 032-settings-pane.md — Unified settings surface

> **Status: planned.** Umbrella plan defining the settings pane architecture. Implementation is split
> into sub-plans: 032a (install path), 032b (cache), 032c (graphics), 032d (controls).

## Goal

One coherent settings surface where the player inspects and changes how the game is configured —
content paths, graphics, controls, and the derived-data cache — instead of the current fragmented
state where install-path controls exist only in the first-run picker, and no graphics or controls
settings are exposed at all.

## Problem

### Current state (verified)

- **SettingsUI.cs** — compact pause menu (plan 031). Flight exits, save game, exit-to-menu,
  exit-game only. No settings content.
- **PathPickerUI.cs** — first-run path picker with browse/validate/save/clear. Only shows when no
  install path is configured. Once configured, the player has no way to change it without deleting
  the settings file manually.
- **StartMenuUI.cs** — has a Settings button that currently calls `SettingsUI.Toggle()` (opens the
  pause menu — wrong context for a start menu).
- **Graphics** — zero runtime settings. All display config is compile-time only (1920×1080 borderless,
  Ultra quality, vsync on for Medium+). No resolution picker, quality dropdown, or vsync toggle.
- **Controls** — every script polls `Keyboard.current[Key.X]` directly with hardcoded keys. No
  `.inputactions` file, no remapping, no gamepad support. ~15 scripts with independent bindings.
- **Settings persistence** — only `ContentRootSettingsStore` exists (install path + schema version).
  No general user preferences system. No PlayerPrefs usage anywhere.

### What needs a home

Plan 031 stripped install-path controls from `SettingsUI.cs` because they did not belong in a flight
pause menu. Those controls (browse, validate, save, clear, cache statistics) need a dedicated surface.
Graphics and controls settings have never existed and need to be built.

## Solution

### Architecture

**New file: `SettingsPaneUI.cs`** — dedicated settings pane with vertically stacked sections:

1. **Install Path** (032a) — current path display, Browse, path input, Validate, status, Save/Clear
2. **Cache** (032b) — resolved cache root path, entry counts and total size, Clear Cache with warning
3. **Graphics** (032c) — resolution, fullscreen mode, quality level, vsync toggle
4. **Controls** (032d) — keybinding display and remapping for flight, camera, and editor inputs

**Pane design:** Compact (per user preference), ~450×600 on a 1280×720 canvas. Scrollable if content
exceeds available height. Section headers with dividers. Close button at bottom.

**Persistence:** New `GameSettingsStore` (general-purpose JSON store in `%AppData%/Periapsis/`) for
graphics and controls settings. Install path and cache continue using `ContentRootSettingsStore`.

### Sub-plans

| Sub-plan | Scope | Key files |
|----------|-------|-----------|
| **032a** | Install Path section + pane scaffolding | `SettingsPaneUI.cs` (new), `StartMenuUI.cs` (modify) |
| **032b** | Cache section | `SettingsPaneUI.cs` (modify) |
| **032c** | Graphics settings (resolution, quality, vsync, fullscreen) | `SettingsPaneUI.cs` (modify), `GameSettingsStore.cs` (new), `GraphicsSettings.cs` (new) |
| **032d** | Controls settings (keybinding display and remapping) | `SettingsPaneUI.cs` (modify), `GameSettingsStore.cs` (modify), `InputBindings.cs` (new), migration of ~15 scripts to use centralized binding lookup |

### What does NOT change

- **SettingsUI.cs** — remains the compact pause menu (plan 031 design)
- **PathPickerUI.cs** — remains the first-run flow (unchanged)
- **ContentRootService.cs** — API unchanged, already supports all needed operations

## File Changes Summary (umbrella)

| File | Change | Sub-plan | Rationale |
|------|--------|----------|-----------|
| `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` | New | 032a | Dedicated settings pane with all sections |
| `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` | Modify | 032a | Settings button opens new pane instead of pause menu |
| `data/Settings/GameSettingsStore.cs` | New | 032c | General-purpose JSON settings persistence |
| `data/Settings/GraphicsSettings.cs` | New | 032c | Graphics settings model and runtime application |
| `data/Settings/InputBindings.cs` | New | 032d | Centralized keybinding definitions and lookup |

## Implementation Order

1. **032a** — Install Path section + pane scaffolding (foundation for all other sections)
2. **032b** — Cache section (self-contained, uses existing `CacheManager` API)
3. **032c** — Graphics settings (new persistence layer, new runtime application)
4. **032d** — Controls settings (largest scope — requires migrating ~15 scripts)

Each sub-plan is independent and can be implemented in isolation. 032a must land first because it
creates the pane scaffolding that the other sections attach to.

## Verification (umbrella)

- Start menu Settings button opens the settings pane (not the pause menu)
- All four sections are visible and functional
- Settings persist across sessions (close and reopen the game)
- Graphics changes apply immediately (resolution, quality, vsync, fullscreen)
- Control remapping works and persists
- ESC menu in flight still opens the compact pause menu (unchanged)
- First-run path picker still works when no install path is configured

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| 032d (controls) requires migrating ~15 scripts from hardcoded keys to centralized lookup | High | Do it incrementally — start with flight controls, then camera, then editor. Each script can be migrated independently. |
| Graphics changes mid-session may cause visual glitches (resolution change, fullscreen toggle) | Medium | Apply changes immediately but show a "Revert if unreadable after 5s" prompt for resolution changes |
| Input remapping is complex and error-prone | Medium | Start with a read-only display of current bindings. Remapping UI can be phase 2. |
| Pane may become too tall with all four sections | Low | Make it scrollable. Each section is collapsible (header click toggles content). |

## Future Enhancements

1. **Audio settings** — volume sliders, audio device selection
2. **Gamepad support** — currently completely absent, would require significant work
3. **UI scale** — canvas scaler reference resolution is hardcoded to 1280×720 in multiple scripts
4. **HDR / color space** — currently Gamma, could expose Linear option
5. **Per-scene keybinding contexts** — flight vs editor vs menu could have different binding sets
