# 295 task — Engine throttle and heat glow

Read `docs/plans/295-engine-throttle-glow.md` first, then `AGENTS.md`, `godot/README.md`, plan 284's Outcome (emission at rest) and plan 265 (heat tint).
Branch `295-engine-throttle-glow` in its own worktree. Set `PERIAPSIS_KSP_INSTALL` for every `dotnet test`. Harness runs use temp saves and settings roots only.

## Read for context

- `data/Model/ModelAnimation.cs` (material curves), `sim/Presentation/ClipPose.cs`, `ClipTargets.cs`, `HeatTint.cs`, `ExhaustRules.cs`
- `data/Parts/DeployAnimationData.cs` (how a module is read from the config)
- `godot/Scripts/ModelBuilder.cs` (shared materials, emission operator), `VesselNodes.cs`, `DeployNodes.cs` (clip target resolution), `PartHeatNodes.cs`
- `unity/Assets/Periapsis/Scripts/PartHeatTint.cs`, `PartVesselRenderer.cs` (`RebuildChildren`, the per-part update loop)

## Blocks

1. `PartGlowData` and `PartGlow` with the hand-value tests and the census test.
2. Godot `PartGlowNodes`, wired in `VesselNodes` (inputs, solid thrust, carry across rebuilds).
3. Unity `PartGlowPresenter` (+ `.meta`), wired in `PartVesselRenderer`; `PeriapsisHarness.GlowReport`.
4. `glow` scenario (`GlowCheck`), `heat` check reads the override copies and reports at ratio 0 and 1.
5. Finish: full `dotnet test Periapsis.sln` once, regression scenarios once, Unity offline compile, README and known-bugs.

## Acceptance criteria

- [x] Rule tests pass; census numbers recorded in the plan
- [x] Godot `glow`: rest 0 glowing surfaces, positions equal the reference, emission equals the clip colour, closed form met, shots viewed
- [x] `heat` still passes plan 284's check (0 glowing at ratio 0)
- [x] Unity compiles offline as C# 9 with plugins built from the worktree
- [ ] Unity play-mode reading (`PeriapsisHarness.GlowReport()` on the pad at throttle 0 and 1, `UseSavesRoot(<temp>)` first): not run, see Outcome

## Notes

- Never write the main checkout's `unity/Assets/Periapsis/Plugins`; build the netstandard2.1 DLLs into a temp dir for the offline compile.
- A head must write the driven colour at rest too (the white authored colour of Shrimp, Mite and Pollux).
