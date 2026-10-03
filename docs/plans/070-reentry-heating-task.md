# 070 task — re-entry heating and part overheating

Read `docs/plans/070-reentry-heating.md` first for the full architectural context.

**Rules**
- Stop before committing.
- `unity/Assets/**` is C# 9: no file-scoped namespaces, no `with` on structs, no raw strings, no `global using`.
- After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. Do not hand in-Editor checks back to the user.
- Never use the reference game's name, body names or crew species name in code or comments (workshop
  `format-docs/06-terminology.md`). Config keys and part names are matched strings and are fine as literals.
- Never read `unity-merged/`, `decompiled/` or `RECONSTRUCTION-NOTES.md`. Thermal behaviour is designed here, not
  reconstructed.
- Every numeric constant carries a doc comment with its label: **[C]** (read from a file), **[P]**, **[H]**
  (designed, tuned). See the plan's table under Solution.

**Read before starting**
- `sim/Thermal/ThermalModel.cs`, `ThermalState.cs`, `ThermalProfile.cs`, whole.
- `sim/Physics/PoweredPhysics.cs`: `StepCoastThermal`.
- `sim/Aero/VesselAeroSampler.cs` and `sim/Aero/DragOcclusion.cs`, whole — the per-part exposure source.
- `sim/World/World.cs`: `WorldVessel`, `DecouplerSplit`, `RemoveParts`, `SetParachuteStates`.
- `sim/Save/FlightSave.cs`: the `PERIAPSIS_PARACHUTE_STATES` read and write.
- `sim/Presentation/DemoFreePlaySession.cs`: `Step`, `StepPowered`, `ApplyImpactResult`, `FormatImpactMessage`,
  `RailsHandoffAllowed`, `_currentWarpRate`, the dry-mass lookup builder.
- `data/Parts/PartCrashTolerance.cs` (pattern for the reader), `data/Parts/PartDefinition.cs`.
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` (`Launch`, `DropTest`, `Describe`, `DescribeImpact`,
  `StepSim`, `Quicksave`/`Quickload`), `FlightMessage.cs`, `DebugOverlay.cs`.
- `docs/plans/062-part-crash-tolerance.md` (removal path) and `051` (state persistence).
- Workshop: `../format-docs/04-specification-standard.md`, `09-simulation-core.md` §2.7.

### Block 1 — spec step (workshop, `../format-docs/`)
- [ ] PART-anchored census of `maxTemp`, `skinMaxTemp`, `emissiveConstant`, `thermalMassModifier`,
      `heatConductivity`, `heatProduction`, `skinInternalConductionMult`: files with key / PART files, value
      distribution, count of lines with a trailing `// = N` comment. Tool takes the corpus path as an argument.
- [ ] State the effective value of `maxTemp = A // = B` lines per the config spec's comment rule.
- [ ] Spec text in `01` (PART key set) and `09` (PART pairs table, §2.7), with the 04 header and labels;
      `00-project-plan.md` updated with the numbers.
- [ ] Queue entry in `docs/observations/QUEUE.md` for the meaning of `maxTemp`.
- [ ] Also read the `Physics.cfg` thermal values listed in the plan (values only).

### Block 2 — thermal key reader (data)
- [ ] `data/Parts/PartThermal.cs`: per `PartDefinition`, the limit (min of `maxTemp` and `skinMaxTemp` if both),
      emissivity, thermal mass modifier, conductivity, heat production, each with a public fallback constant
      (limit 2000 K, emissivity 0.4, modifiers 1.0 — all [H]).
- [ ] A reader for the `Physics.cfg` thermal values used (shock scalar, exponent, integration-warp cap, skin lerp
      rate), with fallbacks equal to the shipped values only if the file is absent in tests.
- [ ] `PartThermalTests`: key read; missing → fallback; skin limit wins when lower; corpus-backed "N of M parts
      use the limit fallback", skipped without a corpus.

### Block 3 — per-part model (pure sim)
- [ ] `sim/Thermal/PartThermalModel.cs` per plan §C: heat capacity, convective heating toward a recovery
      temperature blended to the shock temperature over the mach band, exposed area from drag-cube area ×
      (1 − occlusion), radiative cooling to ambient, conduction over assembly edges, engine heat, semi-implicit
      integration with substeps. Returns new temperatures and the overheated ids.
- [ ] Designed constants public and labelled [H]; an engine-heat switch.
- [ ] `ThermalModel.cs`: doc comment only, pointing at the new model.
- [ ] `PartThermalModelTests`: every Unit case in the plan's Verification (bounded, vacuum cooling vs
      hand-computed εσAT⁴/C, shielding with reversed flow, conduction conservation, engine heat, limit edge,
      step-size convergence).

### Block 4 — world state and save
- [ ] `WorldVessel` gains an optional temperature map by instance id plus a setter, like chute state.
- [ ] `DecouplerSplit` and `RemoveParts` partition it by ownership; destroyed ids dropped.
- [ ] `FlightSave`: `PERIAPSIS_PART_TEMPERATURES` write and read; absent node → null map (ambient).
- [ ] Tests: partition on both operations; save round trip; old save loads.

### Block 5 — session wiring
- [ ] `StepPowered`: after aero sampling, build per-part exposure, run the thermal step, store temperatures.
      Impact resolution runs first in a step; thermal then runs on the survivors.
- [ ] Overheat → a thermal sibling of `ApplyImpactResult`: format message first, `World.RemoveParts` with the
      dry-mass lookup, rebuild flight, recompute thruster; total loss uses the existing total-destruction path.
- [ ] Sibling formatter "<title> overheated" with the same truncation as `FormatImpactMessage`.
- [ ] Rails warp and warp above `thermalMaxIntegrationWarp`: analytic relaxation toward ambient, no destruction,
      clamp below limit on entering rails.
- [ ] Public read accessors for the HUD/overlay: per-part temperature, limit, exposure; hottest ratio.
- [ ] Run `unity/sync-plugins.ps1`.

### Block 6 — HUD, overlay, harness (Unity, C# 9)
- [ ] HUD heat indicator: hidden < 50 %, amber ≥ 50 %, red ≥ 80 % of the hottest part's limit.
- [ ] `DebugOverlay`: per-part T / limit / exposure, hottest first.
- [ ] `PeriapsisHarness`: `PlaceOnReentry(altitude, speed, flightPathAngle, attitude)`, `DescribeThermal()`,
      a run-and-record helper (peak T per part, overheat events, until landed/crashed/time limit),
      `SetPartTemperature(instanceId, kelvin)`.

### Block 7 — tune and accept (Editor)
- [ ] Run every In-Editor case in the plan's Verification table through the harness. Tune only the [H]
      constants. Record final constant values and the measured peaks/ratios in an `## Outcome` section of the plan.
- [ ] Profile the thermal step on a ~30-part craft; report ms/frame.
- [ ] Update `docs/plans/known-bugs.md` (chute entry, any deferrals found).

**Acceptance**
- [ ] All unit tests pass; existing thermal and 062 tests unchanged and green.
- [ ] Starter-craft ascent: no overheat, peak ratio < 0.8.
- [ ] Retrograde pod + shield re-entry survives; prograde nose-first and engine-first steep cases lose the
      leading part with a HUD message.
- [ ] Hottest part in a re-entry is the geometrically leading part.
- [ ] Quickload restores temperatures within 1 K; rails warp cools and destroys nothing.
- [ ] Every constant labelled; spec step committed to the workshop with denominators.

**Seams to review** (see `how-to-implement-a-plan.md`): flow direction frame vs drag-cube face frame; sign of
`(recovery − T)`; temperature map keyed by the same instance ids as `RemoveParts`; thermal destruction and impact
destruction in the same step not double-removing a part.
