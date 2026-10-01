# 061 task — flight stage Δv and a staged burn gauge

Read `docs/plans/061-flight-stage-delta-v.md` first for the full context, especially its **Corrections**
section.

**Rules**
- Stop before committing.
- `unity/Assets/**` is C# 9.
- After any `sim/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP.

**Read before starting**
- `sim/Craft/EditorStageAnalysis.cs`, the whole file. Note these:
  - `ComputePartMasses`, `StartingResourceMass` and `BuildSyntheticInventory`, which read the config;
  - `DropDecoupledParts` and `CollectDescendants`;
  - `ComputeStageDeltaV`.
- `sim/Craft/ActiveEngines.cs`: `BuildThruster`, `BuildThrusterGroups`, `LiveGroups`, `BuildFeedSections`.
- `sim/Resources/ResourceInventory.cs`: the feed-section overloads of `MixBurnTimeAvailable` and
  `DrainablePropellantMass`.
- `sim/Resources/ResourceTank.cs`.
- `sim/Craft/CraftAssembly.cs`: `CraftAssemblyPart.MassKg` and `ParentInstanceId`.
- `sim/Vessel/BurnEstimate.cs`.
- `sim/Craft/StageStack.cs`: `StageStackRow`, `BuildStageStack`, `ComputeFuelFraction`.
- `sim/Presentation/DemoFreePlaySession.cs`: the staging block, `RecomputeThrusterFromActivated`,
  `BuildFlightHudSnapshot`, and the warp-to-node call to `BurnEstimate.Compute`.
- `sim/World/World.cs`: `DecouplerSplit`.
- `unity/Assets/Periapsis/Scripts/FlightHud.cs`: the stage fuel bar build, `PositionStageFuelBar`, the burn
  bar build, and `UpdateBurnBar`.
- `tests/Periapsis.Sim.Tests/EditorStageAnalysisTests.cs`.

### Block 1 — pin the editor (before touching it)
- [ ] Add an exact-value test (1e-9) recording today's per-stage Δv and TWR for:
  - the two decoupler craft in `EditorStageAnalysisTests`;
  - one synthetic craft built from `CraftAssemblyPart`s or a draft that needs no install.
- [ ] Write down which tests actually ran and which returned early because `KspCorpus.InstallRoot` was null.

### Block 2 — shared walk
- [ ] `sim/Craft/StageWalk.cs`: the walk moved out of `EditorStageAnalysis`. It takes:
  - `CraftAssemblyPart`s, with ancestry via `ParentInstanceId`;
  - a source giving dry mass and tanks per part;
  - a burning-engines rule per stage.
- [ ] `EditorStageAnalysis` becomes the config source plus the own-engines rule over `StageWalk`. Its public
      API stays the same. Correct the class remark about which engines count.
- [ ] The Block 1 pins and all existing editor tests pass unchanged.

### Block 3 — ratio-limited fuel
- [ ] Fuel burned per stage becomes the mix-limited usable mass on the feed tanks, via `MixBurnTimeAvailable`
      × ṁ with the allowed tank indices.
- [ ] Test an off-ratio tank set against a hand value: rocket equation from the declared amounts, densities and
      Isp.
- [ ] The balanced pins stay unchanged. **If any pin moves, stop and report it**. Do not update the pin.

### Block 4 — `FlightStageAnalysis` and `BurnEstimate`
- [ ] `sim/Craft/FlightStageAnalysis.cs` must:
  - take its source from `CraftAssemblyPart.MassKg` of the surviving parts and the live tanks keyed by
    `OwnerPartInstanceId`;
  - use the cumulative rule: the activated engines still attached, plus each later stage's engines;
  - skip stages above `CurrentStage`;
  - make the first row the active stage;
  - output the rows and the total.
- [ ] `BurnEstimate` capacity uses the feed sections of the activated engines. Duration and countdown maths
      stay unchanged.
- [ ] Tests: every Unit bullet in the plan's Verification. Assert against independently summed masses and
      amounts, never against an expression the code under test also computes.
- [ ] Run the plugin sync.

### Block 5 — session and snapshot
- [ ] Cache the analysis on the session using the plan's §B key and the 0.25 s limit. The three snapshot
      callers must not trigger recomputes, and nothing may allocate per frame.
- [ ] `StageStackRow.DeltaVMetresPerSecond` is filled from the cache. Keep `FuelFraction`.
- [ ] Snapshot fields `BurnActiveStageDeltaV` and `CraftTotalDeltaV`. `BurnStagingRequired` and warp-to-node
      come from the new capacity.

### Block 6 — HUD and known bug
- [ ] Stage fuel bar label `"NNN m/s"` (`"x.x km/s"` from 10 km/s), with the label widened. The stack header
      shows the total with a vacuum marker.
- [ ] Burn gauge: three band `Image`s (active, amber `#FF9933`, red) replace the single fill, with sizes from
      the plan's §D. During a burn they are derived from the remaining Δv.
- [ ] `_burnBarStagingLabel` becomes the red `"SHORT n m/s"` line. `"> STAGE"` is unchanged.
- [ ] Add a `known-bugs.md` entry: `World.DecouplerSplit` shares dry mass by part count instead of by mass.

### Block 7 — harness and in-Editor check
- [ ] `PeriapsisHarness`: spawn a craft in a circular orbit (wrap `CraftSpawn.ToCircularOrbit` or the session's
      orbit-spawn path), and add a node by prograde, normal and radial (wrap
      `TryAddManoeuvreNode`).
- [ ] Run every row of the plan's in-Editor table on a two-stage craft. Record the numbers here: pad per-stage
      vs VAB, the band sizes for the three node sizes, a mid-burn rocket-equation sample, and the profiler GC.
- [ ] The whole sim suite is green. Report passed/total.

### Seams to review
- Editor and flight must agree on the same ids and ancestry (`PartInstanceId` vs entry id), and on the same
  units (kg vs tonnes: the editor's `MassTonnes` is multiplied by 1000).
- The gauge's scale must use the same Δv the bands are cut from: node vs remaining.
- `BurnEstimate` and the stack must use the same capacity.
