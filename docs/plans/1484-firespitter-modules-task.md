# Task 1484: Firespitter module support

Read `docs/plans/1484-firespitter-modules.md` for the design, the provenance and the gaps. Owner approved the plan; implemented directly in one branch.

## Blocks (file and what it holds)

1. `data/Parts/Modules/FirespitterModules.cs`: `FsEngineDefinition`, `FsPropellerSpinnerDefinition`, `FsAlternatorDefinition`, `FsWheelDefinition`, `FsEditorAidDefinition` (7 names), `FsCurve` (Firespitter curve strings), `FsRpm` (rotor rule). Registered in `ModuleBehaviourRegistry.BuiltIn`.
2. `data/Parts/Modules/ModuleBehaviour.cs` (`PropSpins(module, part)`), `PartGlowData.cs` (`PropSpinSpec.Firespitter`/`DuplicatedBlades`, `ModuleScalarIds.EngineRpm`), `PropSpinRules.cs` (`NextFirespitter`).
3. `sim/Craft/StockEngineSpec.cs` and `DemoEngineModule.cs`: `RpmSpoolSpec` and its parse; `sim/Presentation/DemoFreePlaySession.cs` (`StampEngineSpool` rotor branch, `_engineRpm`, `EngineRpm`, alternator fractions, `HasLockedEngineActive`), `DemoFreePlaySession.Hover.cs` (`@engineRpm` scalar).
4. Wheel: `data/Parts/WheelPartData.cs` (`SpinAboutZ`, `SpinScale`, `ModelColliderName`, `SuspensionAxisLocal`), `FirespitterWheelGeometry.cs` (collider chunk, down axis), `PartDefinition.WheelModelGeometry`, `sim/Presentation/PartModelData.cs` (reads it), `PartPoseRules.Wheel` (axis and scale), `DemoFreePlaySession.cs` (`WheelLocalDown` in the consensus, the contact axis and the part down).
5. Reader fix: `data/Model/MuReader.cs`, `MuMeshExtractor.cs`, `MuTextureTable.cs` (tag 29 is 80 bytes), `docs/02-mu-model-container.md` (row 29), `data/Parts/WheelColliderPose.cs` (comment: now a no-op).
6. Head: `godot/Scripts/PartSpinNodes.cs` (the rpm scalar, all blur copies), harness `godot/Scripts/Harness/Flight/FirespitterCheck.cs` (scenario `firespitter`, wired in `Boot.cs` and `Harness.cs`), `EditorCheck.PartMods.cs` (`-mods-az a,b`), craft `tools/bench/firespitter-biplane.craft`.
7. Docs: `docs/43-mod-compatibility.md` (Firespitter row and the dependency rule), `sim/Docs/ModCompatibilityNotes.cs`, `sim/Docs/ModdingSurfaceDoc.cs` and `docs/42-modding-surface.md` (the 11 new names), `docs/plans/known-bugs.md` (the biplane gear item deleted), `docs/00-project-plan.md`.

## Acceptance

- [x] The biplane engine stages, activates, winds up by the published rate, gives the published thrust and fuel flow (test, harness).
- [x] The propeller spins with the rotor and blurs above half speed (harness picture).
- [x] The biplane gear's wheel and hub are coaxial, the wheel rolls on its gear (harness pictures, test).
- [x] No new warnings; quick tier green; docs 42 and 43 regenerated and checked.

## Outcome

Filled in by the merge (see the plan's section 6 and the project plan).
