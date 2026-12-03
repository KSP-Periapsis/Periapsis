# 1619 task: modhost native DLL layer, slice 8

Plan: `1619-modhost-slice8.md`. Done by one delegated agent on the experimental branch.

## Steps
- [x] modsigs on the corpus DLLs that call `AddModApplication` (6) for the toolbar and `Localizer` members they bind.
- [x] `partInfo.title` resolved; `Localizer.GetStringByTag`/`TryGetStringByTag`/`CurrentLanguage`; `GameHooks.Language`.
- [x] Working `ApplicationLauncher` stand-in; provider `ToolbarButtons`/`ToolbarPress`, Ready after the first flight step; sim `ExternalToolbarButton`.
- [x] Godot rail `SetExternalButtons`; `ExternalGuiLayer`: clipped canvas items per scroll view, cursor editing, window to front when new or clicked.
- [x] `ExternalGuiTextEdit` (sim) and the recorder's focus/cursor.
- [x] Tests `ModToolbarTests` (2), `ModGuiWindowTests` rename typing, `ExternalGuiTextEditTests` (2).
- [x] Harness: dmagic script toolbar, capacitor window, tag, clip and rename steps; `editor-part-mods -mods-dll-slider`.
- [ ] Goal 5 (another mod's module from its DLL): not done.

## Runs
- Quick tier: three `Passed!` lines: ModHost.Native 5 of 5, Data 1,325 of 1,329 (4 skipped), Sim 6,062 of 6,066 (4 skipped), 0 failed.
- Modhost tests with the corpus: 27 of 27 passed (24 before).
- `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
- Godot `-harness science -science-script dmagic` (layer on, DMagic + Near Future Electrical, `KSP-modtest` as `-install`, background, `--audio-driver Dummy
  --max-fps 30 --resolution 1600x900`, `PERIAPSIS_QUALITY=0`, temp saves/settings): 24 of 24 (two earlier runs failed on the rename step: the popup was
  under the main window, and a click landed on the still-drawn capacitor window; both fixed).
- Godot `-harness editor-part-mods -mods-dll-slider` (same setup): 0 failures.
- No Godot or test process left running.
