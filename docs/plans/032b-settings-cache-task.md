# 032b-settings-cache-task.md — Implementation task

Read `docs/plans/032b-settings-cache.md` for full architectural context. Read
`docs/plans/032-settings-pane.md` for the umbrella plan.

**One block.** Adds the Cache section to the settings pane created by 032a. Do it, stop, let the
user verify in the Editor. Do not commit. Do not merge.

## Source files to read first

- `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` — the pane created by 032a. You'll add a
  section to its content area.
- `data/Cache/CacheManager.cs` — `GetCacheRootPath()`, `GetStatistics()`, `ClearCache()`.
  `CacheStatistics` has `MeshCount`, `TextureCount`, `TotalSizeBytes`, `TotalSizeMB`.
- `unity/Assets/Periapsis/Scripts/ContentRootService.cs` — `Instance.CacheManager`.

## Block 1 — Cache section

**File:** `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` (modify)

Add a "Cache" section below the Install Path section. Use `CreateSectionHeader()` from 032a.

Contents:
- **Cache root path label** — `TextMeshProUGUI`, shows `CacheManager.GetCacheRootPath()`. White text.
  This is the resolved path, not a reconstruction. If it contains "DefaultCompany" or "LocalLow",
  that's a regression canary.
- **Statistics label** — shows mesh count, texture count, and total size formatted as human-readable
  (e.g., "30 meshes, 120 textures, 1.5 GB"). Format bytes: < 1024 → "X B", < 1024² → "X KB",
  < 1024³ → "X MB", else → "X.X GB".
- **Clear Cache button** — on click, shows a confirmation prompt (see below). On confirm, calls
  `CacheManager.ClearCache()` and refreshes the statistics label.

**Confirmation prompt:**
- A small overlay panel (same pattern as the quit confirmation in `SettingsUI.cs`): "Clear the
  entire derived cache? The next load will rebuild from scratch (~2-3 minutes)." with "Clear" and
  "Cancel" buttons.
- The prompt is a child of the settings pane canvas, centered, hidden by default.

**Refresh:**
- Call a `RefreshCacheSection()` method when the pane is shown (in `Show()`) and after clearing.
- This reads `CacheManager.GetStatistics()` and `GetCacheRootPath()` and updates the labels.

## Acceptance criteria

- [ ] Cache section is visible below Install Path
- [ ] Cache root path is displayed and matches `%LOCALAPPDATA%\Periapsis\Cache`
- [ ] Statistics show mesh count, texture count, and human-readable total size
- [ ] Clear Cache button shows confirmation prompt
- [ ] Confirming clears the cache and updates statistics to zero
- [ ] Canceling the prompt does nothing
- [ ] Statistics refresh when the pane is opened
