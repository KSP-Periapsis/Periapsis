# 398-animated-facilities-task.md

Read `docs/plans/398-animated-facilities.md` first, then `AGENTS.md`, `docs/17-ksc-facility-data.md` section 8.5, `docs/30-crew-figure.md` sections 3 to 5. Unity is frozen: nothing under `unity/`.

## Read for context

- `data/Scene/FigureClip.cs`, `FigureAnimator.cs`, `CrewFigureReader.cs` (the clip parser and the player the figure uses)
- `data/Scene/FacilityModelExtractor.cs` (`BuildNode`, `IncludeSkin`), `FacilitySiteSource.cs`, `SurfaceObjectSource.cs`
- `godot/Scripts/FacilityTreeBuild.cs`, `SkinNodes.cs`, `CrewFigureActor.cs` (how a skinned figure is posed), `FlagLibrary.cs` (the pole cloth is painted by object name)
- `godot/Scripts/LookCheck.cs`, `LookCheck.Lights.cs`, `SurfaceObjectsCheck.cs` (scenario structure)

## Blocks

1. `data/Scene` float curves and `FacilityNodeAnimation`; `ObjectNode.Animation`; the extractor reads the `Animation` component (class 111: slots, default clip at byte 16, wrap and play-automatically at the tail); the two sources switch skin and animation on.
2. `godot/Scripts/FacilityAnimator.cs` and the `FacilityTreeBuild` changes (names, skinned meshes as meshes of their own, finish step); `Animators()` on the two node classes.
3. Harness: scenario `facility-animation` (`LookCheck.Animation.cs`) and the beacon phase of `surface-objects`.
4. Tests, spec, docs, backlog.

## Acceptance

- [ ] `dotnet test` prints two `Passed!` lines; `FacilityAnimation398Tests` (7) pass with an install (set `PERIAPSIS_KSP_INSTALL`).
- [ ] `dotnet build godot/Periapsis.Godot.csproj` and `sim/` for all targets succeed.
- [ ] `-harness facility-animation -site pad` exits 0: every animator's curves bind (0 unbound), raw key error under 0.05 degrees, the cloth travels at least 0.1 m, no edge outside 0.6 to 1.7, seam 0, cost under 2 ms a frame, every clock moves.
- [ ] `-harness surface-objects` with `PERIAPSIS_SURFACE_VIEWS=island-top,beacon` exits 0: alpha 1, 0, 1 at 0, 2.5 and 4.98 s; the picture differs.
- [ ] Pictures of the flag at four moments look like cloth on a pole.
- [ ] Backlog stub and its README row removed; `docs/00-project-plan.md` item added.

## Notes

- Every new source file starts with the licence header. No game content is copied; names in project text are the install's data literals only where a loader must match them (`_Color.a`, bone names are read, not hardcoded).
- Harness runs: temp `-saves`, `-content-settings`, `-game-settings`; never launch from a loop; one launch at a time.
