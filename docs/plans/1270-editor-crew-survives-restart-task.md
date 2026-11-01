# Task 1270: editor crew and saved identity survive a restart

Done (see the plan):

1. `sim/Craft/EditorCrewFile.cs` (write, read, saved identity).
2. `VesselEditor`: write in `WriteAutosave`/`Launch`; read in `RestoreAutosave` after refreshing the roster; `RequestSave` through `EditorCraftFiles.SaveNeedsOverwriteConfirm`.
3. Tests in `tests/Periapsis.Sim.Tests/EditorCrewRestartTests.cs`.

Acceptance: probe core + lab (2 named scientists) + 4-seat can (all Empty); restart; re-enter the building: lab names and the empty seats are as chosen; Save of the same name overwrites without the question.
