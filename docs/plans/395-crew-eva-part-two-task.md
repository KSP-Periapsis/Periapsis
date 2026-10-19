# 395-crew-eva-part-two-task.md - task document

Read `docs/plans/395-crew-eva-part-two.md` for the architecture. Plans 348, 358, 362, 367, 388 are the neighbours.

## Blocks

1. `data/Parts/EvaSuitData.cs`: read `walkSpeed`, `strafeSpeed`, `runSpeed`, `helmetOff*` from the `KerbalEVA` module of the first `kerbalEVA*` part. Test against the install (gated).
2. Roster: typed readers (Courage, Stupidity, IsBadass, IsVeteran, HelmetOn, LampColour) over `Preserved`; `WithPair`; a roster update method.
3. Sim: run in `EvaMotion`/`StepEva`; lamp and helmet in a new `DemoFreePlaySession.EvaSuit.cs`; menu actions; `CrewMotion.LampColour/HelmetOn`.
4. Input: `crew.eva_lamp` U; plant flag to G; FlightInput edge; session call.
5. Rows: crew panel detail and the person's window.
6. Godot: figure lamp light, helmet hiding; harness script `suit`.
7. Docs: backlog stub trimmed, known-bugs seats line deleted, plan outcome.

## Acceptance

- [ ] Spec numbers match the install
- [ ] run 5.5 m/s forward only, none with the pack on
- [ ] lamp toggles, saves, colour from roster
- [ ] helmet rules and hysteresis
- [ ] roster round trip byte-identical
- [ ] key tests updated
- [ ] sim builds all targets and godot builds
- [ ] `dotnet test` two `Passed!` lines

Conventions: licence header on new files; no float `==`; no trademarks in text; test the person on two bodies where a body matters.
