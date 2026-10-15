# Godot vessel editor, part B: staging editor and crew (stub, planned as 275)

**Goal.** The Godot editor (plan 274) builds, saves, loads and launches a craft but has no staging column and no crew assignment, so every launched craft takes the sim's default staging. Port the Unity `EditorStagingUI`, `EditorStagingDragItem`/`DropZone`/`StageDragItem`, `EditorCrewUI` and the stage analysis display to the Godot head, in the kit's style, on the shared rules.

**Diagnosis so far.**
- The rules are mostly shared already: `EditorAssemblyDraft` (stages, `AddStage`/`InsertStageAtBottom`/`RemoveStage`/`MoveStage`, `AssignStage`, `GetStages`, `GetUnstagedEntries`) and `EditorStageAnalysis` (delta-v and TWR per stage), written to and read from `.craft` by the shared writer and loader. What is missing is the Godot view and its drag and drop.
- Crew assignment needs the roster and the capacity rule (`PartCrewCapacity`); check what `EditorCrewUI` keeps in Unity-only code and move it to `sim/` first.
- The flight stage stack (`Ui/StageStackView`, plan 267) is the nearest existing view to reuse for the staging column.
- Done when: a craft staged in Godot (decouplers and engines assigned to stages, one stage moved, crew in a pod) saves a `.craft` the Unity editor opens with the same stages and crew, and the Godot editor's stage delta-v equals the sim's for the same craft.
