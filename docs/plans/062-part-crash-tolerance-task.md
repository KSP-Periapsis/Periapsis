# 062 task — per-part crash tolerance

Read `docs/plans/062-part-crash-tolerance.md` first for the full architectural context.

**Rules**
- Stop before committing.
- `unity/Assets/**` is C# 9: no file-scoped namespaces, no `with` on structs, no raw strings, no `global using`.
- After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. Do not hand in-Editor checks back to the user.
- Never use the reference game's name, body names or crew species name in code or comments (docs/06).
  Part names are matched config strings and are fine as literals.
- Label guesses: the tolerance meaning is [P], the fallback and the layer band are [H]. Say so in doc comments.

**Read before starting**
- `sim/Physics/ObstacleContact.cs` and `sim/Physics/VesselCollisionShape.cs`, whole files.
- `sim/World/World.cs`: `DecouplerSplit` (whole), `SplitInventory`, the `WorldVessel` record.
- `sim/Presentation/DemoFreePlaySession.cs`:
  - `LandSpeedThresholdMetresPerSecond`, `ApplySurfaceHold`, `AdvanceRailsCheckingContact`, `PinToRadius`;
  - `ConsumePendingFacilityContacts`, `GetVesselCollisionSpheres`;
  - the staging block that calls `DecouplerSplit` and rebuilds `_flight`, and `RecomputeThrusterFromActivated`;
  - `IsCrashed` / `IsLanded` and their reset points.
- `sim/Craft/FlightStageAnalysis.cs`, for how catalogue dry mass is obtained per part.
- `data/Parts/PartDefinition.cs` (`SourceNode`, `MassTonnes`).
- `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs`, `FlightMessage.cs`, `DebugOverlay.cs`, and in
  `PeriapsisHarness.cs` the members `Launch`, `PlaceOverFacility`, `Describe` and `StepSim`.
- `docs/plans/known-bugs.md`, the `DecouplerSplit` dry-mass entry.

### Block 1 — tolerance reader (data)
- [x] `data/Parts/PartCrashTolerance.cs`: given a `PartDefinition`, return its `crashTolerance` in m/s.
      Missing or unparseable → a public fallback constant (9 m/s, [H]).
- [x] `PartCrashToleranceTests`:
  - the key is read;
  - missing → fallback;
  - over the loaded catalogue (skip if no corpus, like the other corpus-backed tests), print and assert-report
    how many parts use the fallback, as "N of M".

### Block 2 — part id on spheres and contacts
- [x] `CollisionSphere` gains the part instance id. Set it at every level of `VesselCollisionShape.Derive`;
      null for the bounding-sphere level.
- [x] `ObstacleContact` gains an optional part instance id.
- [x] `VesselCollisionProbe` fills it from the sphere that hit.
- [x] Existing tests compile and pass. No behaviour change in this block.

### Block 3 — `ImpactResolution` (pure sim)
- [x] `sim/Physics/ImpactResolution.cs`. Implement the plan §B cascade, with these inputs and outputs:
  - **inputs:** spheres with ids, attitude, surface-relative velocity, angular velocity, impact normal,
    tolerance by part id, optional first-hit part id;
  - **outputs:** destroyed entries (id, closing speed, tolerance) and a verdict (None / Partial / Total).
  - The layer band (0.3 m, [H]) is a public constant.
- [x] `ImpactResolutionTests`: every case listed under the plan's Verification → Unit → Cascade.

### Block 4 — World: remove parts, dry mass by catalogue
- [x] Extract `DecouplerSplit`'s tree build, component search, per-piece state, inventory partition,
      activated-id partition and vessel creation into one private helper.
  - The helper takes the set of edges to cut and the set of parts to drop.
  - `DecouplerSplit` behaviour is otherwise identical, including ejection impulse.
- [x] Optional dry-mass-by-instance-id lookup on both operations:
  - each piece's dry mass = Σ of its parts;
  - with no lookup, keep the part-count share.
- [x] New remove-parts operation:
  - primary = the root's piece, else the heaviest piece by catalogue dry mass (ties broken by root-first order);
  - tanks owned by dropped parts are discarded;
  - chute state follows ownership, as on staging.
  - Returns the number of extra pieces, or a result that says whether nothing survived.
- [x] Find out how a landed non-primary vessel is held today (search `Sit`, `LANDED`, debris on the pad). Then
      follow the plan §C rule: hold them landed if that works, otherwise remove them and add a known-bugs
      entry.
- [x] `WorldRemovePartsTests`: every case in the plan's Verification → Remove parts. Update the existing
      `DecouplerSplit` tests whose dry-mass expectations change, and add the heavy-upper-stage case.

### Block 5 — session wiring
- [x] The session builds the dry-mass lookup from `_partCatalogueByName` (catalogue dry mass, as
      `FlightStageAnalysis`) and the tolerance lookup.
- [x] Pass the dry-mass lookup to the staging `DecouplerSplit` call.
- [x] Terrain touchdown in `ApplySurfaceHold`: when the vessel has assembly parts and a catalogue, run the
      cascade with local up. Otherwise keep the 80 m/s rule.
- [x] Facility contacts in `ConsumePendingFacilityContacts`: the same, using the contact normal and the
      reported part id. `ObstacleContactResolution` still does the position/velocity correction. The crash
      classification for vessels with part data comes from the cascade.
- [x] Outcomes, as in plan §D:
  - **Partial:** remove parts, then rebuild `_flight` from the new primary as the staging block does.
    Recompute the thruster. Take the landed path.
  - **Total:** today's crashed path.
- [x] Keep a last-impact record (time, speed, destroyed entries) readable by Unity.
- [x] Session tests: the four outcomes, plus a craft without part data still using 80 m/s.

### Block 6 — Unity
- [x] `FlightMessage` line on a partial or total impact: titles, three max, then "+N more".
- [x] `DebugOverlay`: last impact.
- [x] `PeriapsisHarness`: a drop-test entry (height above terrain, downward speed, upright, ω = 0, at the
      space centre). Add the last impact to `Describe`.
- [x] Plugin sync; the Editor compiles clean.

### Block 7 — acceptance in the Editor
- [x] Run every row of the plan's acceptance table with the drop test. Record measured speed, destroyed parts
      and the resulting mass in the plan's Outcome section.
- [x] For the legs row, record the sphere heights of the legs and the engine.
- [x] Partial destruction → quicksave → quickload: destroyed parts still gone.

### Block 8 — docs
- [x] `docs/observations/QUEUE.md`: a `crashTolerance` meaning entry (template `_TEMPLATE.md`).
- [x] `docs/plans/known-bugs.md`: close the `DecouplerSplit` dry-mass entry with the fix, and file anything
      found in Block 4 or Block 7.
- [x] Plan Outcome section, with the measured acceptance numbers.

**Acceptance**
- [x] Sim suite green, with the total count reported.
- [x] All acceptance-table rows measured in the Editor and matching, or each mismatch filed with numbers.
- [x] No caller outside the fallback still compares against `LandSpeedThresholdMetresPerSecond`.
