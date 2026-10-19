# 357 task - Jet exhaust by engine type, plume size, landing gear brakes, low-speed surface chatter

Read `docs/plans/357-jet-exhaust-brakes.md` first. Branch `357-jet-exhaust-brakes`. Done in one pass, no delegation (owner's brief: one agent, worktree).

- [x] `EngineEffects` (sim/Presentation): per engine mode, read `powerEffectName` / `runningEffectName` / `spoolEffectName` and their `EFFECTS` particle entries; flame style, anchor transform, emission curve, diamonds; hand-value and stock-engine tests
- [x] `PlumeStyle` gains `AfterburnerFlame`, `ShockBlue`, `ShockRed`; `ExhaustRules.EvaluateFlame`; `RenderPartSnapshot.EngineSecondaryMode` filled from the vessel's engine modes
- [x] Godot `PlumeNodes`: nozzles from the effect's transform, no flame when the effects define none, per-mode style, width scale, neighbouring nozzles never overlap
- [x] Harness `plumes`: census counts nozzles without flame, length checked per style, `PERIAPSIS_PLUME_GALLERY=1` takes one close-up per engine kind
- [x] `GroundContactDynamics.BrakeForceLimit`: a gear brake holds at least the grip of its rated load, the contact grip limits it
- [x] `ControlSurfaces.LowSpeedFade` and its use in `FlightSession`: below 20 Pa no surface authority, no trim integration, command fades in to 100 Pa
- [x] `Brakes357Tests`, `EngineEffects357Tests`
- [x] `plumes` harness, targeted tests, full `dotnet test` once
