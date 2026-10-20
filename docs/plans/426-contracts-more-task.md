# 426 task — More contract types, contract markers, reputation trend and agency logos

Read `docs/plans/426-contracts-more.md`, plans 421 and 422, and `docs/36-contracts.md`. Follow `AGENTS.md` (Agent working rules: own worktree, temporary saves and settings for harness runs, `--audio-driver Dummy`, no helper scripts, no Unity edits). Stop before committing unless told to merge.

## Read first

- `sim/Contracts/*` (model, generator, engine, texts, tuning, world), `data/Contracts/ContractsCatalogue.cs`, `tests/Periapsis.Sim.Tests/ContractFixture.cs` and `Contracts421Tests.cs`.
- `sim/Presentation/DemoFreePlaySession.Contracts.cs` (observations, events, the stranded-person host), `MissionControlModel.cs`.
- `sim/Presentation/OrbitLines.cs`, `godot/Scripts/Map/MapView.cs`, `MapView.Landing.cs`, `MapLandingMarkers.cs`, `OrbitLineNodes.cs`, `MapView.Station.cs`.
- `godot/Scripts/Hub/HubView.cs`, `godot/Scripts/Ui/MissionControlWindow.cs`, `godot/Scripts/FlagLibrary.cs`, `godot/Scripts/Boot/MissionControlCheck.cs`.

## Blocks

1. Model, world info, texts; data tests.
2. Survey (maker, parameter, experiment event).
3. Station and base with part, resource and crew requests.
4. Tour with tourists.
5. Session wiring.
6. `ContractTargets`, ghost orbit lines and markers.
7. Map, tracking station and flight markers.
8. Reputation trend arrow and agency logos.
9. Harness screenshots, docs, full test run.

## Acceptance criteria

- [ ] Each new type (survey, station, base, tour): generation reproducible and gated; completion, and failure or expiry where it applies; rewards worked by hand.
- [ ] Every new text key resolves in the install's dictionary; the plural tags of the tour texts render.
- [ ] A survey waypoint completes only from the experiment run inside its range and band; a station, base or request needs one vessel that meets all of it.
- [ ] The map shows the ghost orbit of a satellite contract with a match indicator, a waypoint marker on the body, the target body highlighted; the tracking station shows offered ones; a waypoint in range shows in flight.
- [ ] The reputation trend arrow and an agency logo show; screenshots of a survey waypoint and an orbit target in the map.
- [ ] `dotnet test Periapsis.sln` two `Passed!` lines (or the relevant classes with the reason stated); `sim/` both targets and `godot/` build.

## Notes

- Every number the data lacks is a labelled tuning row (`[H]`) and an owner item. No project-authored words where the install has them.
- Avoid the strategies (Administration, the reward pipeline hook) and commnet (antenna) files; rebase before merging.
