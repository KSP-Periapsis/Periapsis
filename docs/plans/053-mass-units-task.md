# 053 task — one property, one unit (mass)

Plan: `053-mass-units.md`. Read it first, especially the unit table and the test-fixture rule.
Branch: `053-mass-units` (from `main`, after 052 merged). Stop before committing. C# 9 in `unity/Assets/**`.
No float `==`. Report counts with denominators. **Never loosen an assert or rescale an expected
number without a written reason in the test.**

Read before starting: `AGENTS.md` ("Mass units: tonnes vs kg"); `data/Parts/PartDefinition.cs`;
`data/Craft/CraftMassEstimate.cs`; `sim/Craft/CraftAssembly.cs` (`Build`, `ResourceMassForPart`);
`sim/Craft/CraftResourceBuilder.cs`; `sim/Resources/ResourceInventory.cs`, `ResourceTank.cs`;
`sim/Config/ResourceDefinitionConfig.cs`; `DemoFreePlaySession.ConvertStockPartMassesToSi` and its
three call sites; `tools/Headless/Program.cs` ~1540.

## Block 0 — baseline (no code changes)
- [ ] Scratch test (deleted before handoff): for every stock craft in the install's `Ships/` folders
      and every `DemoFreePlaySession`-based fixture, record dry kg, wet kg, CoM and scalar MoI through
      the **current** flight path (converted catalogue). Save the table to the scratchpad, not the repo.

## Block 1 — boundary helper
- [ ] `sim/Units/MassUnits.cs`: `TonnesToKg`, `PartMassKg(PartDefinition)` (null when the part has no
      mass). Tests: 0.84 t → 840 kg; null mass → null.

## Block 2 — resource side (rename only, values already kg)
- [ ] `ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(dir)` replaces
      `DensitiesFromDirectory`; delete the `tonnesPerUnit` argument. Update all 11 callers.
- [ ] `ResourceDefinition.DensityKgPerUnit`, `ResourceTank.ContentsMassKg`,
      `ResourceInventory.DryMassKg` / `TotalMassKg` / ctor `dryMassKg` / `WithDryMassKg`,
      `CraftInventoryBuild.*Kg`.
- [ ] Suite result identical to before this block (same pass count, zero new failures).

## Block 3 — `CraftAssemblyPart.MassKg` (rename only)
- [ ] Rename; update the 5 production constructors and the test constructors.
- [ ] Suite identical to before this block.

## Block 4 — the semantic change
- [ ] `PartDefinition.Mass` → `MassTonnes`. `CraftDryMassEstimate.TotalMass` → `TotalMassTonnes`.
      `CraftWetMassEstimate`: read each field; if any sums tonnes with kg, fix it and say so.
- [ ] Delete `ConvertStockPartMassesToSi` (3 call sites) and the headless conversion. Flight passes
      the raw catalogue.
- [ ] Convert at the boundaries with `MassUnits`: `CraftAssembly.Build` (dry part mass),
      `CraftResourceBuilder` (inventory dry mass), `CraftSpawn`, `EditorAssemblyDraftCraftLoader`
      if it produces sim-side mass.
- [ ] New test: `CraftResourceBuilder` on the **raw** catalogue for pod + `Decoupler_1` +
      `fuelTankSmall` + `liquidEngine3_v2` gives dry 1,465 kg, fuel 1,040 kg, total 2,505 kg,
      numbers hand-computed from the config values in the test.

## Block 5 — editor side
- [ ] `EditorAssemblyDraftEntry.MassTonnes`; draft `mass`/`childMass` parameters → `massTonnes` /
      `childMassTonnes`. `EditorAssemblyDraft.Snapshot` converts to `CraftAssemblyPart.MassKg`.
- [ ] `EditorStageAnalysis`: use `MassUnits`; delete its local `* 1000.0`.
- [ ] Unity: `ThrustHUD`, `PlacementController`, `EditorStagingUI`, `DemoFreePlayHost`.
- [ ] `EditorStageAnalysisTests` regression (~1,724 m/s) still passes unchanged.

## Block 6 — triage
- [ ] `dotnet test Periapsis.sln`. For **every** test whose result changed since Block 3: list it in
      the handoff with (a) old vs new number, (b) why: "expectation used mixed/mis-scaled mass" →
      fix the expectation with a comment, or "fixture meant kg" → fix the fixture to tonnes.
- [ ] Re-run the Block 0 measurement. Report "N of N craft identical" for dry, wet, CoM, MoI. Any
      difference is a bug in this change until explained.

## Block 7 — docs and wrap-up
- [ ] `AGENTS.md` "Mass units": replace with the plan's unit table and the rule (config-facing =
      tonnes and named so; sim-facing = kg and named so; convert only via `MassUnits`).
- [ ] Grep checks: no `\.Mass\b` on the renamed types; mass `* 1000` only in `MassUnits.cs`.
- [ ] `powershell -File unity/sync-plugins.ps1`; Unity console clean after recompile.
- [ ] `docs/00-project-plan.md`: add 053 with the evidence (suite count, craft denominator).
- [ ] Stop before commit. Hand off with: files changed, the triage list, the baseline comparison.
