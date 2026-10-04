# 071 task — crew and EVA

Read `docs/plans/071-crew-and-eva.md` first for the full architectural context. Three sub-plans, each on its
own branch and with its own gate: **071a → 071b → 071c**. Do not start a sub-plan before the previous one is
accepted.

**Rules**
- Stop before committing.
- `unity/Assets/**` is C# 9: no file-scoped namespaces, no `with` on structs, no raw strings, no `global using`.
- After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. Do not hand in-Editor checks back to the user.
- Naming (docs/06): no game title, no crew species name, no body names in code, comments, UI text or
  generated crew names. Save keys (`ROSTER`, `KERBAL`, `crew`, `kerbalEVA`, `EVA Propellant`, `CrewCapacity`)
  are matched literals: allowed only as string constants in the reader/writer, in backticks in prose.
- Never read `unity-merged/`, `decompiled/`, `RECONSTRUCTION-NOTES.md`.
- Never load or copy any model, texture or flag image from the reference install for the crew figure or flag.
- Every tuning constant is public, grouped, and doc-commented `[H]` / "our choice".

**Read before starting**
- `sim/World/World.cs`: `WorldVessel`, `DecouplerSplit`, `RemoveParts`, `Decouple`, `Undock`, `TailSplit`,
  `TryDock`, `FindDockablePairs`, `SetLandedBodyFixed`, `FromFlightSave`, `ToFlightStateTree`.
- `sim/Save/GameSave.cs`, `FlightSave.cs`, `FlightVesselSnapshot.cs`, `GameFolder.cs`.
- `sim/Presentation/DemoFreePlaySession.cs`: `PrimaryVesselIndex` and all uses, the staging block that
  rebuilds `_flight`, `ApplySurfaceHold`, `ConsumePendingFacilityContacts`, `MaintainNearbyPhysics`,
  `PrepareWorldForSave`, `ApplyLoadedVesselState`; `DemoFreePlaySession.Debris.cs` whole.
- `data/Parts/PartCrashTolerance.cs` (pattern for the capacity reader), `data/Parts/PartDefinition.cs`.
- `unity/Assets/Periapsis/Scripts/Surface/*.cs` (walk maths, camera up-vector), `PeriapsisHarness.cs`,
  `InputBindings.cs`, `VesselEditor/EditorLaunchUI.cs`, `VesselEditor/VesselEditorController.cs`.
- Plans 007, 062, 065, 067.

## 071a — crew model

### Block A1 — spec census (workshop)
- [x] Census every `.sfs` in the reference install for `ROSTER`/`KERBAL` keys, `PART` `crew =`, VESSEL
      `type = EVA` and the `kerbalEVA` part, using `../format-docs/analysis-tools/census.ps1` (path as argument). Report
      "N of M" per key.
- [x] Add the section to `../format-docs/01-config-container-format.md` with confidence labels; update
      `../format-docs/00-project-plan.md`; refresh the `docs/` copy.

### Block A2 — capacity and roster (data + sim)
- [x] `data/Parts/PartCrewCapacity.cs`: `CrewCapacity` → int, missing/unparseable → 0. Test: catalogue
      report "N of M" with capacity > 0 and the total.
- [x] `sim/Crew/`: crew member record (id, name, role, status), roster, project-authored name generator
      (own syllable tables, deterministic from a seed), default roster for new games.
- [x] `WorldVessel` gains optional occupancy (part instance id → crew ids) and a vessel kind
      (Craft / Eva / Flag), default Craft.
- [x] `CrewAssignment`: default fill (pilot into root command part, then part order, never above capacity)
      and apply-manifest.

### Block A3 — persistence
- [x] `crew = ` lines per PART in `ToFlightStateTree`, read back in `FromFlightSave`; `ROSTER` in the game
      save; `GameSave.CurrentFormatVersion` = 4; version 3 loads with default roster, no seats.
- [x] Unknown `KERBAL` keys round-trip verbatim.

### Block A4 — world consistency and losses
- [x] Every split partitions occupancy by part ownership; `TryDock` merges.
- [x] `RemoveParts` marks occupants of dropped parts lost and exposes them in the result; total loss and
      067 rails destruction lose all aboard. Last-impact record lists lost crew.
- [x] Session: fill seats at launch (manifest if given, else default).
- [x] Tests: conservation (aboard + lost constant) over every split/remove case; save round-trip; v3 load.

**Gate 071a:** suite green; plugin sync; in Editor launch a crewed craft, add a temporary `DescribeCrew` to
the harness (kept for 071c), quicksave/quickload identical.

## 071b — EVA physics

### Block B1 — control switching
- [x] `World.MoveToFront(index)`; session switch that reorders, remaps or clears every stored vessel index
      in one place, and rebuilds `_flight` as the staging block does. Only within the bubble.
- [x] Tests: state vectors unchanged by a switch; switch to a decoupled stage and back.

### Block B2 — `EvaMotion` (pure sim)
- [x] Ground mode: gravity, hold at clearance = sphere radius, tangent-plane walk, turn, slope slide limit,
      landing-speed death threshold.
- [x] Space mode: body-frame translation thrust burning `EVA Propellant`, rate-limited rotation, point drag in
      atmosphere.
- [x] Tests from plan Verification → `EvaMotion` (assert against F/m·t, declared rate, gravity).

### Block B3 — EVA, boarding, flag operations
- [x] EVA out: seat → new Eva vessel beside the source part, source velocity, propellant full; switch to it.
- [x] Bubble / rails / held behaviour per plan §10 (reuse 067 paths; Eva sphere collides).
- [x] Board: nearest part with free capacity within distance and relative speed limits; remove Eva vessel;
      switch to the boarded vessel.
- [x] Flag: ground mode only; new Flag vessel held body-fixed, name + planter saved; not switchable.
- [x] Tests from plan Verification → Boarding and flag persistence.

**Gate 071b:** suite green; plugin sync; harness-only Editor checks (EVA, walk, board) via temporary
`RunCommand` calls if 071c harness entries are not yet in.

## 071c — presentation and controls

### Block C1 — harness first
- [x] `PeriapsisHarness`: `DescribeCrew`, `Eva`, `SetEvaInput`, `Board`, `PlantFlag`, `SwitchTo`; crew in
      `Describe` and `DescribeImpact`.

### Block C2 — visuals
- [x] `CrewFigureRenderer`: procedural primitive figure (capsule, helmet sphere, backpack), role colour.
- [x] `FlagRenderer`: pole + quad, project-authored default texture.
- [x] Vessel renderer selects by kind.

### Block C3 — input, camera, UI
- [x] `InputBindings`: walk/jetpack, roll, board, plant, switch.
- [x] Camera retargets on switch; closer default for Eva; up vector from local vertical.
- [x] Crewed part menu: occupants with EVA button. `FlightMessage` lines for EVA, board, flag, crew lost.
- [x] Editor manifest panel (`EditorCrewUI`) → `EditorLaunchUI` → session.

### Block C4 — acceptance
- [x] Run every row of the plan's in-Editor table over the Unity MCP and record measured values in the plan's
      Status header (as plan 067 does). Console clean.
- [x] `known-bugs.md`: record deferred limits (no far switching, no interiors, primitive figure).

## Implementation notes
- Seams to review: EVA thrust frame (EVA body frame vs world), walk direction vs local vertical, Unity Y-up vs
  sim Z-up, index remap after `MoveToFront`, crew conservation across every split.
- Do not modify plan 007's Surface mode beyond extracting shared helpers.
