# 032b-settings-cache.md — Cache section in settings pane

**Status: PLAN.** Companion task doc: `docs/plans/032b-settings-cache-task.md`. Second of a
four-part series under umbrella plan `032-settings-pane.md`. Adds the Cache section to the
settings pane created by 032a. **Depends on 032a** (pane scaffolding).

## Goal

Show the player where their derived-data cache lives, how big it is, and give them a way to clear
it — turning "where is my cache and what is in it" into a question the game answers about itself.

## Problem

`CacheManager` already computes cache statistics (`GetStatistics()`) and can clear the cache
(`ClearCache()`), but nothing displays this information. The cache root is logged on every run and
carries a `README.txt`, but the player has no in-game visibility into it.

This section was originally specified as block 10 of plan 030, then cut because it belongs with the
settings surface rather than bolted onto a loader plan.

## Solution

### Cache section in `SettingsPaneUI.cs`

Add a new section below Install Path with:

- **Cache root path** — display the resolved path from `CacheManager.GetCacheRootPath()`. Must read
  as one product-named folder (e.g., `C:\Users\<name>\AppData\Local\Periapsis\Cache`). If a company
  segment or `LocalLow` appears, plan 030's root change has regressed — displaying the resolved path
  (not a reconstruction) is the canary.
- **Statistics** — mesh count, texture count, total size (formatted as MB/GB). From
  `CacheManager.GetStatistics()`.
- **Clear Cache button** — calls `CacheManager.ClearCache()`. Shows a confirmation prompt before
  clearing, warning that the next run will be on the cold path (several minutes of work on the
  reference install).

### Measured figures (from plan 030, for reference)

| Fact | Value |
|---|---|
| Cache root (Windows) | `%LOCALAPPDATA%\Periapsis\Cache` |
| Body-texture blobs | ~1.1 GB / 30 files |
| Part-texture blobs | ~0.36 GB projected across 632 PNGs |
| Part previews | ~492 of 516 parts |
| Config index | ~5 MB |
| Projected total | ~1.5 GB |

Cache size was explicitly accepted at this scale. Do not reopen that decision here.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` | Modify | Add Cache section below Install Path |

## Implementation Order

1. Add Cache section to `SettingsPaneUI.cs` (path label, statistics display, clear button)
2. Add confirmation prompt for Clear Cache
3. Verify in Editor

## Verification

- Cache section is visible below Install Path in the settings pane
- Cache root path matches `%LOCALAPPDATA%\Periapsis\Cache` (no company segment, no `LocalLow`)
- Statistics display mesh count, texture count, and total size in human-readable format
- Clear Cache button shows confirmation warning before clearing
- After clearing, statistics update to show zero entries
- Clearing the cache does not crash or hang the game
- Next run after clearing takes the cold path (expected — several minutes on reference install)

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Clear button silently costs the player a multi-minute cold start | Medium | Confirmation prompt with explicit warning: "This will require a full cache rebuild on next load (~2-3 minutes). Continue?" |
| Statistics scan may be slow for large caches | Low | `GetStatistics()` does a directory walk — acceptable for ~1.5 GB. If it becomes a problem, cache the result and refresh on demand. |
| Clearing cache while game is running could cause issues | Low | `ClearCache()` deletes files on disk. In-memory caches are separate. The next load will rebuild from disk. No risk to the current session. |
