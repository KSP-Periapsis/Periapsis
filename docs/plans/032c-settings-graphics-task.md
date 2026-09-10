# 032c-settings-graphics-task.md — Implementation task

Read `docs/plans/032c-settings-graphics.md` for full architectural context. Read
`docs/plans/032-settings-pane.md` for the umbrella plan.

**Three blocks.** Block 1 creates the persistence layer. Block 2 creates the graphics model.
Block 3 adds the Graphics section to the pane and wires startup application. Do all three, stop,
let the user verify in the Editor. Do not commit. Do not merge.

## Source files to read first

- `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` — the pane from 032a/032b.
- `data/Content/ContentRootSettingsStore.cs` — pattern for JSON persistence (Newtonsoft.Json,
  `%AppData%/Periapsis/`). Follow this pattern for `GameSettingsStore`.
- `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` — `Start()` method, where graphics settings
  should be applied on launch.
- Unity APIs you'll call: `Screen.resolutions`, `Screen.SetResolution()`, `Screen.fullScreenMode`,
  `QualitySettings.names`, `QualitySettings.SetQualityLevel()`, `QualitySettings.vSyncCount`.

## Block 1 — `GameSettingsStore.cs`

**File:** `data/Settings/GameSettingsStore.cs` (new)

Responsibility: general-purpose JSON settings persistence. Separate from `ContentRootSettingsStore`
(which is content-location-specific).

- Static class in namespace `Periapsis.Data.Settings`.
- File path: `%AppData%/Periapsis/settings.json` (use `Environment.SpecialFolder.ApplicationData`).
- `Load<T>()` — reads JSON, deserializes to `T`. Missing/corrupt file → returns `default`.
- `Save<T>(T settings)` — serializes to JSON, writes atomically (temp file + move, same pattern as
  `CacheManager.SaveManifest()`).
- Uses Newtonsoft.Json (already a project dependency). `Formatting.Indented`, `NullValueHandling.Ignore`.
- The file holds a single JSON object with keys for each settings category: `{"graphics": {...}, "controls": {...}}`.
  For now, implement load/save for the whole object. A `GameSettingsFile` model class holds optional
  `GraphicsSettings` and `ControlsSettings` properties.

## Block 2 — `GraphicsSettings.cs`

**File:** `data/Settings/GraphicsSettings.cs` (new)

Model class in namespace `Periapsis.Data.Settings`.

Properties:
- `int ResolutionWidth` (default: `Screen.currentResolution.width` at time of first load)
- `int ResolutionHeight` (default: `Screen.currentResolution.height`)
- `int FullscreenMode` (0=Windowed, 1=Fullscreen, 2=Borderless; default: 2)
- `int QualityLevel` (0-5; default: 5)
- `int VSyncCount` (0=off, 1=on, 2=half; default: 1)

Methods:
- `void Apply()` — calls `Screen.SetResolution(ResolutionWidth, ResolutionHeight, fullscreenMode)`,
  `QualitySettings.SetQualityLevel(QualityLevel, true)`, `QualitySettings.vSyncCount = VSyncCount`.
- `static GraphicsSettings CreateDefault()` — returns defaults from current screen resolution.

Note: `Screen.currentResolution` is a Unity API, so the default values must be set when `Apply()`
is first called or when the settings are first loaded in a Unity context. In the `data/` project
(netstandard2.1), `Screen` is not available. Handle this by having the Unity-side code fill in
defaults before first save.

## Block 3 — Graphics section + startup wiring

**File:** `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` (modify)

Add a "Graphics" section below Cache.

Contents:
- **Resolution dropdown** — `TMP_Dropdown`. Populate from `Screen.resolutions`, deduplicated by
  (width, height), sorted by width then height descending. Display format: "1920x1080". On value
  changed, update the `GraphicsSettings` model but do NOT apply yet (wait for Apply button).
- **Fullscreen mode dropdown** — `TMP_Dropdown`. Options: "Windowed", "Fullscreen", "Borderless".
- **Quality level dropdown** — `TMP_Dropdown`. Populate from `QualitySettings.names`.
- **VSync dropdown** — `TMP_Dropdown`. Options: "Off", "On", "Half Refresh".
- **Apply button** — calls `GraphicsSettings.Apply()` and `GameSettingsStore.Save()`.
- **Resolution revert prompt** — after Apply, if resolution changed, show a 5-second countdown:
  "Resolution changed. Click Revert if unreadable." with a "Revert" button. If Revert is clicked,
  restore the previous resolution. If the countdown expires, the change is confirmed.

**State:**
- Load `GraphicsSettings` from `GameSettingsStore` when the pane is shown.
- Populate dropdowns from current settings.
- Apply button saves and applies.

**File:** `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` (modify)

In `Start()`, after `BuildUI()`:
- Load `GraphicsSettings` from `GameSettingsStore`.
- If settings exist (not default), call `Apply()`.
- This ensures graphics settings are applied before the start menu is visible.

## Acceptance criteria

- [ ] `GameSettingsStore.cs` exists and compiles
- [ ] `GraphicsSettings.cs` exists and compiles
- [ ] `settings.json` is created at `%AppData%/Periapsis/settings.json` after first save
- [ ] Graphics section is visible below Cache
- [ ] Resolution dropdown lists available resolutions
- [ ] Fullscreen mode dropdown has three options
- [ ] Quality level dropdown lists all six quality levels
- [ ] VSync dropdown has three options
- [ ] Apply button saves settings and applies them immediately
- [ ] Resolution change shows revert prompt with 5-second countdown
- [ ] Settings persist across sessions
- [ ] Graphics settings are applied on game start (before start menu)
