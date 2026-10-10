# 134 task — editor attach diagnosis

Read `docs/plans/134-editor-attach-diagnosis.md`, the known-bugs entry "Editor: cannot attach a chute to the pod top",
and `AGENTS.md`.

Read:
- `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` (`EvaluateCandidate`, `TryGetMatingNode`,
  how a part is taken in hand from the catalogue);
- the draft's `IsNodeOccupied` and how occupancy is built on load (grep in sim/ and in the editor's controller);
- `EditorAssemblyDraftCraftLoader` / `Writer`;
- the harness `EditorBuildTestCraft`, `EditorSaveCraft`, `EditorLoadCraft`.

1. Implement `DiagnoseAttach` (plan §1) and the harness wrapper. It must not change any state; if taking a part in hand
   is needed to call `TryGetMatingNode`, use the catalogue part definition directly instead.
2. Read the occupancy-on-load code and say, from the code, whether a stack node can stay "occupied" after load when
   nothing is attached (for example a node keyed by the writer's attN strings, or a parent-side key the loader records
   differently). If you find a defect, fix it in sim with a unit test (save, load, then occupancy equals what is really
   attached).
3. C# 9, with no raw newline in a string literal. Offline compile the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.
   If sim changed: `dotnet test Periapsis.sln` green and `powershell -File unity/sync-plugins.ps1`.

Do not commit, and do not open Unity.

## Acceptance

- [x] DiagnoseAttach + harness; occupancy-on-load reading; fix + test if a defect
- [x] Live repro (reviewer)
