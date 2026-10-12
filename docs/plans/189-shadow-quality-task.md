# 189 task

Read `docs/plans/189-shadow-quality.md`, `AGENTS.md` (C# 9 in unity/; netstandard2.1 plugins; run sync-plugins after
data/ changes; Mass-unit table irrelevant). Context: `data/Settings/GraphicsSettings.cs`, `GameSettingsStore.cs` and
its tests, `unity/Assets/Periapsis/Scripts/GraphicsSettingsApplier.cs`, `BodyRenderer.cs` (~line 480–495, sun light
shadows), `SettingsPaneUI.cs` (`BuildShadowRows`, `OnShadowsChanged`, `PopulateDropdown`, how other dropdown rows are
built and applied), `BootArguments.cs` and its caller.

## M1
- [x] `ShadowQuality` + constants + migration + tests (`dotnet test Periapsis.sln` green), sync-plugins
- [x] applier + sun type per level; a run-time change re-applies to the live sun
- [x] settings dropdown replaces the toggle
STOP after M1 and report.

## M2
- [x] `-shadow-benchmark <s>` (+ optional `-shadow-benchmark-view map`): settle 5 s, per level apply → 2 s → record
  N s; log `[Periapsis.ShadowBench] level=<name> frames=<n> mean_ms=<x> p95_ms=<y>`; then `Application.Quit()`. Use
  unscaled frame time. Document in `docs/TESTING.md`.

Compile-check Unity scripts per AGENTS.md. Never read/write outside the repo. Do not commit.
