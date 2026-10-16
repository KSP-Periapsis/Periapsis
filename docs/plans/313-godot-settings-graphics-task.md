# 313 task — Godot settings: resolution with revert, shadow quality levels

Read `AGENTS.md` (harness runs use temp roots: `-saves`, `-content-settings`, `-game-settings`, `-cache`, `-out`; targeted runs while working, the full `dotnet test Periapsis.sln` and the regression scenarios once at the end), `docs/plans/how-to-implement-a-plan.md`, `docs/plans/godot/parity-audit.md` (gap 10, "shadow quality tables"), plans 273 and 280 Outcomes. Branch `313-godot-settings-graphics`.

## Blocks

1. **Shared rules** in `data/Settings`: `ShadowQualityRules` (Off/Low/Medium/High to light, cascades, map size), `ResolutionRules` (the picker's list, the label, the countdown label) and `RevertCountdown`. Tests `GraphicsRulesTests`.
2. **Unity calls them**, behaviour unchanged (`GraphicsSettingsApplier.ApplyShadows`, `SunShadowType`, `GetAvailableResolutions`, `FormatResolution`; `SettingsPaneUI` countdown constant and label). Offline compile at C# 9 against plugins built from this worktree.
3. **Godot Graphics page**: resolution picker (windowed), apply at once, countdown prompt (Keep / Revert), expiry reverts and stores nothing; shadow quality row (Off, Low, Medium, High) driving the sun through the shared table; the distance slider stays (shared, plan 280).
4. **Harness `settings`**: every level sets the sun as the table says; a pick expires and is reverted; a pick plus Keep stays and is stored; screenshots read.
5. **Finish**: `settings`, `shadows`, `launch`, then the full suite and the regression list once.

## Acceptance

- [ ] Shared tables and rules in `data/Settings`, tested with hand values
- [ ] Unity offline compile: no errors
- [ ] `settings` (both phases), `shadows` and `launch` pass with temp files only
- [ ] `dotnet test Periapsis.sln` prints two `Passed!` lines
- [ ] Owner's real settings untouched
