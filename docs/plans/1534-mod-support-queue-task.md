# Plan 1534 task doc

- [x] `ObjectJettisonSpec`, `ModuleBehaviourDefinition.ObjectJettison`, `ModuleBehaviourRegistry.ObjectJettisonOf` (data).
- [x] `CraftAssemblyPart.JettisonedObjects`/`JettisonOnly`, flight save keys, `RenderPartSnapshot`, adapter.
- [x] `World.AddObjectDebris` (shared core with `AddCradleDebris`), `DemoFreePlaySession.ReleaseObjects`, stage press, part action, mass tables, debris classification.
- [x] Godot: `PartVisibility.ApplyJettisoned`, `GodotClipTree.FindAllBelow`, `VesselNodes` call sites; `-harness staging` reports the jettison numbers.
- [x] `mods/NearFuture/Sim/MultiJettisonBehaviour.cs`, registered; module and compatibility notes; `docs/42`, `docs/43` regenerated.
- [x] Tests: `MultiJettisonTests` (with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS` set: ran, 2 passed).
- [x] Stub and backlog README updated; `docs/00-project-plan.md`.
