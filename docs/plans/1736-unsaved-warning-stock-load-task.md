# Task: plan 1736, unsaved-work question before any craft load

Scope: the editor's craft picker (Load), its load path, and the state it compares against. Stay out of the wheel steering (plan 1732) and the editor symmetry rotation (plan 1733).

1. `sim/Craft/EditorUnsavedWork.cs`: new pure check `WouldLoseWork(draft, savedState)`.
2. `godot/Scripts/Editor/VesselEditor.cs`: `_savedState` (set by Save, LoadFile, launch; cleared by Clear), `LoadAfterAsking` (the picker's pick goes through it), `OpenLoad` made public.
3. `data/Strings/*.cfg` (seven locales): three `#PERI_ed_discard_*` / `#PERI_ed_unsaved_would_be_lost` keys.
4. `tests/Periapsis.Sim.Tests/EditorUnsavedWorkTests.cs`: five tests of the decision.
5. Harness `editor-unsaved`: `godot/Scripts/Harness/Editor/EditorCheck.Unsaved.cs`, registered in `EditorCheck.cs` (flag, dispatch, name) and `godot/Scripts/Boot/BootFlow.cs` (scenario list and creation).

Do not touch: the wheel steering, the symmetry rotation, `LoadFile`'s own behaviour, the game's quit and load prompts (`PauseMenu`, `QuickSave`).

Checks to run:
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 new warnings.
- `dotnet test tests/Periapsis.Sim.Tests --filter EditorUnsavedWorkTests` and the editor history tests (`EditorTools393`, `EditorSubassembly`).
- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: two `Passed!` lines.
- Godot editor binary, `--path godot -- -harness editor-unsaved` (background, `--audio-driver Dummy --max-fps 30`, temporary `-saves`, `-content-settings`, `-game-settings`, `-out`, `PERIAPSIS_KSP_INSTALL` the read-only install). Look at `editor-unsaved-warning.png` by eye.
