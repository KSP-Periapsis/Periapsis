# 193 task (M2 + M3: sim)

Read `docs/plans/193-animate-generic-deploy.md` (M1 result is the spec), `AGENTS.md`, `docs/plans/111-deployed-drag-cubes.md`.
Reuse plan 111/074's machinery; do not build a parallel one.

Context: `sim/Craft/DeployState.cs`, `sim/Craft/CraftDeployStates.cs` (launch states from `.craft`, defaults),
`sim/Craft/EditorAssemblyDraftCraftLoader.cs`/`...Writer.cs` (deploy state round-trip ~line 760), `sim/Aero/DragCubeBlend.cs`
(`ForDeployFraction`, label constants), `sim/Presentation/DemoFreePlaySession.cs` (`StepDeployStates` ~9040, deploy
overrides for drag, part actions for panels: grep `ExtendPanel|RetractPanel|ToggleGear|DescribePartActions`), the
save path for deploy states (flight saves), `data/Parts` (how module keys are read from `PartDefinition`).

## M2
- [x] Identify in-scope parts from data: a `ModuleAnimateGeneric` module AND `A`+`B` cubes AND not an engine
  (no `ModuleEngines*`) AND not a grapple (no `ModuleGrappleNode`). Do not hardcode part names. Put the rule in one
  place with an XML doc citing plan 193 M1.
- [x] Launch state: from the craft's `ModuleAnimateGeneric` block `animTime` (0..1 → `DeployState` fraction:
  0 = Retracted, 1 = Extended, in between = settled at that fraction, e.g. Extending paused, or the nearest settled
  phase, your call, documented). Default 0 when absent.
- [x] Transition: `[H]` 3 s full travel (a named constant next to the panel/leg ones), stepped by `StepDeployStates`.
- [x] Toggle action on the part (part window and `ExecutePartAction`), following the panel extend/retract action
  pattern. Use a neutral label ("Toggle"). One-shot parts (`disableAfterPlaying = true`) toggle once only.
- [x] Flight save/load round-trips the state, as panels do. Craft writer writes `animTime` for these parts.
## M3
- [x] `DragCubeBlend.ForDeployFraction` (or a sibling the deploy-override builder calls) resolves `A`/`B`:
  fraction f → blend from `B` (f = 0) to `A` (f = 1). The labels are byte-matched data literals; name the constants.
- [x] Out-of-scope animate-generic parts with A/B cubes fly the cube of their saved `animTime` (no toggle).
## Tests
- [x] resolver: f 0/0.5/1 against the two cubes' areas; a session test with an `mk3CargoBayS`-like fixture (or
  corpus-gated real part): drag at fixed airspeed differs between closed and open by the cube difference; launch state
  read from a craft block with `animTime = 1`; save/load round-trip; one-shot toggles once.
- [x] `dotnet test Periapsis.sln` green; `powershell -File unity/sync-plugins.ps1`.

Do not touch `unity/` except where the part-window action list needs nothing new (M4 is separate). Do not commit.
