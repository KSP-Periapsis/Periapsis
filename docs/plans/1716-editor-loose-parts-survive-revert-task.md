# 1716 task: carry the editor's loose parts through a launch and a revert

Plan: `1716-editor-loose-parts-survive-revert.md`. Issue KSP-Periapsis/Periapsis#10.

## Files

Sim (pure):
- `sim/Craft/EditorLooseParts.cs` (new): `WriteGroups(draft, catalogue)` writes each loose part and what hangs under it as a
  craft text (`ExtractBranch` plus the shared craft writer); `Restore(draft, catalogue, texts, out problems)` reads them back as
  free entries (`EditorSubassembly.FromDraft` for fresh ids, `SetGroupMethod`, stage count raised as needed).
- `sim/Save/RevertRecord.cs`: optional `LooseCraftTexts` (last positional parameter), `LOOSE` node of base64 `craft` values,
  read back by `LooseTextsOf`; a record without them reads as before.
- `sim/Presentation/DemoFreePlaySession.Revert.cs`: `RecordLaunch(..., looseCraftTexts = null)`.

Head (Godot):
- `godot/Scripts/Editor/VesselEditor.cs`: `LooseCraftTexts()` (read at Launch), `RestoreLooseParts(texts)` (after the craft is
  loaded on a revert to the building).
- `godot/Scripts/Hub/Boot.Hub.cs`: `LaunchFromEditor` collects the texts and passes them through `LaunchFromHub` and
  `AskClearLaunchSite` to `RecordLaunchForRevert`.
- `godot/Scripts/Boot.Vessels.cs`: `RevertToEditorOf` restores them; `RecordLaunchForRevert` records them; `RevertToBuildingNow`
  and `RevertToLaunchOf` are `internal` for the harness.
- `godot/Scripts/Harness/Editor/EditorCheck.LooseParts.cs` (new): `-harness editor-loose`.
- `godot/Scripts/Harness/Editor/EditorCheck.cs`, `godot/Scripts/Boot/BootFlow.cs`: the mode flag, the scenario name and the
  registration.

Tests:
- `tests/Periapsis.Sim.Tests/EditorLoosePartsTests.cs` (new, 5 tests).

Docs:
- `docs/plans/known-bugs.md`: the open gap (autosave and `.craft` still drop loose parts).

## Steps

1. Read the launch and revert path: `VesselEditor.Launch`, `LaunchFromEditor`, `RecordLaunchForRevert`, `RevertToEditorOf`,
   `RevertToLaunchOf`, `DiscardFlightForEditor`. Found: loose parts are dropped by `CopyConnectedToRoot` in every writer; no
   editor file stores them.
2. Choose the carrier: craft texts beside the record, not a craft-format change (the loader rejects parentless parts; flight
   and the Ships list read the same files).
3. Sim helper and record field, with the unit tests.
4. Head wiring at launch and at revert to the building; revert to launch keeps the record.
5. Harness scenario, registered like the other editor scenarios.
6. Verify (below), then commit only on the owner's go-ahead.

## Verify

- `PERIAPSIS_KSP_INSTALL="<workshop>/Kerbal Space Program" dotnet test tests/Periapsis.Sim.Tests --filter "FullyQualifiedName~EditorLooseParts|FullyQualifiedName~Revert324|FullyQualifiedName~EditorSubassemblyTests|FullyQualifiedName~CrewManifestSurvivesRevertTests"`
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental` and `dotnet build Periapsis.sln --no-incremental`: no warnings.
- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: both `Passed!` lines (Data and Sim).
- `godot.windows.editor.double.x86_64.llvm.mono.console.exe --max-fps 30 --audio-driver Dummy --path godot -- -harness editor-loose -install <install> -saves <temp> -content-settings <temp file> -game-settings <temp file> -out <temp>`:
  `harness-editor-loose.json` with `"passed": true`; the loose tank's position equal after both reverts.
