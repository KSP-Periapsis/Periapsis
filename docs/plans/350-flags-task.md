# 350-flags-task.md — Implementation task for the flags plan

Read `docs/plans/350-flags.md` for the architecture and `AGENTS.md` for the rules (licence header on every new source file, no
trademarks in text, install read at run time only, never compare floats with `==`, temp saves roots for every run).

## Read first

- `sim/Save/GameInfo.cs`, `GameFolder.cs`, `FlightSave.cs`; `sim/World/World.cs` (`ToFlightSaveText`, `BuildAssemblyPartNode`)
- `sim/Craft/CraftAssembly.cs`, `EditorAssemblyDraft*.cs`; `data/Craft/CraftDocument.cs`
- `sim/Presentation/RenderFrameSnapshot.cs`, `SimPresentationAdapter.cs`, `DemoFreePlaySession.Eva.cs`
- `godot/Scripts/VesselNodes.cs`, `FlagNodes.cs`, `CrewFigureNodes.cs`, `SpaceCentreNodes.cs`, `FacilityTreeBuild.cs`
- `godot/Scripts/Boot/StartMenu.cs`, `Hub/HubView.cs`, `Ui/EditorTopBar.cs`, `Ui/UiKit.cs`, `Ui/UiTheme.cs`, `Ui/CraftPicker.cs`

## Blocks

1. **Data.** `FlagCatalogue` (list, resolve, user folder), `FlagDecalData`, `CraftDocument.MissionFlag`. Tests over synthetic
   folders and, install-backed, over the corpus.
2. **Game and save.** `GameInfo.Flag`; world save text `flag` pair and per-PART `flag`; load; `AgencyFlag` on the session.
3. **Craft and editor.** `CraftAssemblyPart.Flag`, `EditorAssemblyDraft.MissionFlag`, writer and loader; snapshot field.
4. **Planting.** `PlantFlag(flagUrl, plaque)`; the flag part carries the url; plaque pair.
5. **Godot rendering.** `FlagTextures`; decal repaint in `VesselNodes` and the editor's part models; planted flag cloth and plaque;
   pole cloth.
6. **UI.** `FlagPicker`; new game, hub and editor top bar entry points.
7. **Harness and docs.** `flags` scenario, README table, `docs/31-flags.md`, project plan entry.

## Acceptance

- [ ] A new game stores its chosen flag; the hub changes it; both survive save and load.
- [ ] A craft built in the editor carries `missionFlag`; flight shows it on every decal part.
- [ ] A planted flag shows the agency flag and its name or plaque; the hub pole shows the agency flag.
- [ ] Pictures of the picker, an editor craft, a flight craft, a planted flag and the pole.
- [ ] `dotnet test Periapsis.sln` prints both `Passed!` lines; `dotnet build godot/Periapsis.Godot.csproj` clean of new warnings.

## Notes

No install image is copied into the repo. The harness reads flags from the install given by `-install`.
