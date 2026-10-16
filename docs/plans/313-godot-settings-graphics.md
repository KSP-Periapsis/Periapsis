# 313-godot-settings-graphics.md — Godot settings: resolution list with revert, shadow quality levels

**Status:** DONE (2026-10-16). The Unity-side repointing was compile-checked offline only (C# 9); Unity was not run in the Editor.

## Goal

The Godot Graphics page gets a resolution list with a revert countdown and Off/Low/Medium/High shadow quality, and the rules for both live in `data/Settings` so the two heads cannot drift. (From the parity audit, plan 307, gap 10; moved here from the backlog stub `godot-settings-resolution-shadows`.)

## Problem

- The shadow level table (hard or soft, cascades, map size) lived inside Unity's `GraphicsSettingsApplier.ApplyShadows`; the resolution list rule (drop bad sizes, one entry per size, widest first) in `GetAvailableResolutions`; the countdown length and its label in `SettingsPaneUI`.
- Godot had a shadows on/off toggle and no resolution control.

## Solution

- **`data/Settings/ShadowQualityRules`**: `Profile(level)` gives enabled, soft, cascades, tier and map size. Off: none. Low: hard, 2 cascades, 1024. Medium: soft, 2, 2048. High: soft, 4, 4096 (exactly what Unity applied).
- **`data/Settings/ResolutionRules`**: `Available` (drop non-positive, dedupe, width then height descending), `Format`, `CountdownLabelSeconds` (rounded up), `RevertCountdownSeconds = 5`. **`RevertCountdown`** is the countdown state (Running, Expired, Confirmed, Reverted). What expiry means is the head's policy: the Unity pane has only a Revert button and keeps the change on expiry (unchanged); the Godot page has Keep and Revert and reverts on expiry (the owner's rule for this plan: not confirmed means restored).
- **Unity** calls the tables; behaviour unchanged.
- **Godot**: `GodotGraphicsSettings` holds `ShadowQuality` (the level) and the chosen window size (`resolutionWidth/Height`, 0 = none); a file with only the old `shadows` key reads as Low. The level is the Godot head's own setting in `Heads.godot` (default Off, as before; the Unity default is Low and its level lives in the shared graphics category), the distance stays the shared setting. `SunLight.SetShadowQuality` applies the table (shadow on or off, 2 or 4 cascades, directional atlas size and soft or hard filter on the rendering server). The page's resolution picker lists `DisplayApplier.AvailableResolutions` (the standard sizes that fit the screen, plus the screen's own and the window's current size) through the shared rule. It applies to a window (a fullscreen mode keeps the screen size; the picker is disabled then). A pick resizes the window at once, opens a prompt with a countdown and Keep and Revert buttons; Keep stores the size, Revert or the end of the countdown puts the previous size back and stores nothing. A second pick during a countdown keeps the first confirmed size as the way back.
- `DisplayApplier` no longer restores a minimised window when "windowed" is applied (a harness window is minimised, plan 311), and sets a size on a minimised window like on a hidden window.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Settings/ShadowQualityRules.cs`, `ResolutionRules.cs` | New | The shared rules |
| `data/Settings/GodotGraphicsSettings.cs` | Modify | Shadow level, chosen size, copies |
| `unity/.../GraphicsSettingsApplier.cs`, `SettingsPaneUI.cs` | Modify | Call the rules |
| `godot/Scripts/SunLight.cs`, `Settings/DisplayApplier.cs`, `Ui/SettingsGraphicsPage.cs`, `Hub/Boot.Hub.cs`, `Hub/SettingsCheck.cs` | Modify | Levels, resolution, harness |
| `tests/Periapsis.Data.Tests/GraphicsRulesTests.cs` | New | Hand-value tests |

## Verification

Unit tests with hand values; the `settings` scenario (levels, expiry, keep, restart), `shadows`, `launch`; offline Unity compile. Numbers below.

## Outcome

Numbers (2026-10-16, all runs with temp saves, content, settings and cache files; the owner's were not touched).

- **Tests:** `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1013 passed, Sim 2851 passed, 0 failed (two `Passed!` lines). New: `GraphicsRulesTests` (hand values for the four levels, the list rule, the label, the countdown states, the file round trip and the old `shadows` key).
- **Unity:** offline compile at C# 9 against plugins built from this worktree: no errors. Unity not run in the Editor.
- **Shadow levels, `settings` scenario** (the sun read back after pressing each button): Off: shadows off, file 0. Low: on, 2 cascades, 1024 texels, hard. High: on, 4 cascades, 4096, soft. Medium: on, 2, 2048, soft. The 1290 m distance stayed through every level.
- **Resolution:** the list read 10 sizes (1920x1200 down to 1024x768, with the window's 1152x648). A pick of 1920x1200 resized the window at once (read back 1920x1200), the prompt read "Reverting in 5 s", after 5.6 s the window was 1152x648 again, the prompt was closed and the file held no size. Picked again and kept: window 1920x1200, the file held 1920x1200; the restart phase then read 150 % scale and 4x with the stored size.
- **Regression:** `settings` (both phases), `shadows` (identical ratios to main: 0.376, 0.3765, 0.4533, 0.377; 0.376, 0.3765, 0.4258, 1.000 at the 100 m limit), `launch`, `hub`, `camera`, `input` exit 0. Screenshots `settings-graphics.png`, `settings-resolution-prompt.png`, `settings-resolution-kept.png` read.
- **Found on the way:** (1) the `settings` restart phase hung since plan 310: it created the game with the same name as the first phase, which now asks to overwrite; it uses its own name. (2) A minimised harness window does not draw the sun's shadows (the `shadows` scenario read a ratio of 1.0 everywhere with `DisplayApplier` leaving the window minimised); it passes because `DisplayApplier` applying "windowed" at start restores the window (no focus is taken, the no-focus flag stays). Left as it was; a minimised window also does not take a new size, so the settings scenario shows the window for the resolution step.
- **Decision:** the Godot shadow level lives in `Heads.godot` (default Off) rather than in the shared `Graphics.ShadowQuality` (Unity's, default Low), so a Godot run without a settings file still draws no shadows as before; the table and the distance are shared. Moving the level into the shared category is one line in `SettingsService` if the owner wants one setting for both heads (it would make Low the Godot default).
- **Not run:** Unity Editor; the `boot` scenario (needs a picker install setup); fullscreen and borderless resolution behaviour (the picker is disabled there by design).
- **Open owner decision:** should the Godot shadow level stay head-specific (`Heads.godot`, default Off) or move to Unity's shared `Graphics.ShadowQuality` (default Low)? Unresolved at merge; see Decision above.
