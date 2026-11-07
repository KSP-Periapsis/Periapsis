# Plan 1539 task

Move the part action list (`sim/Presentation/PartActions.cs` and the shared `not controlled` reason in the other `DemoFreePlaySession.*` partials), `SettingsCachePage` and `EditorActionGroupsPanel` text into `data/Strings` in all seven languages; add `ActionText` and `MissingKeyScan`; extend `SettingsMenuCheck` and `SettingsCheck` with the missing-key scan; update `backlog/language-support.md`.

Verify: `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` (0 warnings), `OwnTextTests`, `ActionTextTests`, quick tier of `Periapsis.Sim.Tests`, install-backed `MultiJettison`, `PartActionSession`, `EvaPartWindow581`, `InflatableShield493`, `Contracts421`, `PartWindowModel`, `-harness settings-menu`.

## Outcome

Quick tier of `Periapsis.Sim.Tests`: 5785 passed, 3 skipped. Targeted install-backed run: 106 passed. `OwnTextTests` and `LanguageFallbackTests`: 13 passed. Both builds 0 warnings.
