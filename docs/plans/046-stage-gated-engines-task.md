# 046-stage-gated-engines-task.md — Task: stage-gated engines

Read `docs/plans/046-stage-gated-engines.md` for full context, and `docs/plans/045-flight-staging-split.md`
for the staging and split code this builds on. Branch: `046-stage-gated-engines`.

**Do one phase at a time. Stop after each phase and report. Do not commit.**

## Read first

- `sim/Craft/DemoEngineModule.cs` — `TryFindFirst`, `TryParseStockEngine`, `TryCreateStockThruster`
- `sim/Physics/SimpleThruster.cs`, `sim/Physics/PoweredPhysics.cs` (a null thruster means coast)
- `sim/Presentation/DemoFreePlaySession.cs` — spawn ~1870–1915, Stage handler ~1997–2045, respawns
  ~2540–2560 and ~2640–2655, every use of `_thruster`, `BuildGimbalMounts` ~3700–3770
- `sim/World/World.cs` — vessel record, `DecouplerSplit`, `SplitVessel`
- `sim/Resources/ResourceInventory.cs`, `sim/Resources/ResourceTank.cs` (`OwnerPartInstanceId`)
- The 045 session-level staging test and its `teststaging.craft` fixture

## Phase A — only fired engines burn (critical)

1. Red tests. Pad, throttle 1, no Stage: no velocity change and no drain. Add a craft with PART
   order reversed relative to stage order. Confirm the tests fail for the stated reason.
2. `sim/Craft/ActiveEngines.cs`, a pure static helper. Inputs: assembly parts, activated id set,
   catalogue. Output: a combined thruster, or none. It sums thrust and ṁ. The propellant is the
   largest-thrust engine's highest-ratio propellant, with a warning on mismatch. It supports both
   `demo.engine` and stock engines. Write unit tests for it.
3. `World`: an activated-id set on the vessel record, optional and empty by default, with read and
   add operations. Splits give each child the ids of its own parts. Write tests for it.
4. Session:
   - The Stage handler activates the parts with `Stage == firedStage` **before** the decoupler split.
   - `_thruster` becomes nullable and is recomputed after Stage, after a split, on spawn, on both
     respawns and on load. Remove the first-engine-in-PART-order calls from the flight path.
   - At spawn, if no engine has a valid `istg`, activate all engines.
   - Make every reader null-safe: thrust 0, burn estimates report "no engine", physics coasts.
   - Update the comment at ~3293, because the lumped-first-engine limitation is gone.
5. Callers that throttle without staging (tests, `tools/Headless`, `PeriapsisHarness`): add a Stage
   step and list each one. Needing to press Stage on the pad is intended.
6. Run `dotnet test Periapsis.sln` and `powershell -File unity/sync-plugins.ps1`. **Stop and report.**

Acceptance:
- [ ] Pad plus throttle with nothing staged gives thrust 0 and no drain
- [ ] Press 1 runs the lower engine only; press 2 runs the upper engine only. Thrust equals that
      engine's catalogue max
- [ ] The reversed-order craft gives the same results
- [ ] Two engines in one stage give summed thrust, with combined Isp = F / (Σṁ·g₀)
- [ ] A single-engine craft staged once gives the same thrust and Isp as before

## Phase B — own-section fuel

1. `ResourceInventory`: a drain and a drainable-mass query restricted to a set of tank indices,
   still honouring per-tank `NoFlow`.
2. `ActiveEngines`: cut the tree at the decoupler edges still present (045 parent ids, 045's rule
   for which side a decoupler belongs to). Return one group per section that has activated engines:
   thrust, ṁ, propellant and feed tank indices (by `OwnerPartInstanceId`). With no ownership or no
   parent ids, the whole vessel is one section.
3. `PoweredPhysics`, both the `Step` and `StepWithAttitude` paths: applied thrust is the sum of the
   groups, and each group drains its own tanks. `t_fire` is the minimum over groups, then the
   remainder coasts. The session passes the groups in place of the `AllVessel` calls.
4. Flow rule per resource, from data. Parse the `flowMode` of `RESOURCE_DEFINITION` into the
   resource definition, and add `STACK_PRIORITY_SEARCH` to `ResourceFlowModeParser` as a new
   section mode. Feed sets:
   - section mode: own section only;
   - `STAGE_PRIORITY_FLOW` / `ALL_VESSEL`: whole vessel;
   - `NO_FLOW`: the engine's own part only.

   A per-part `RESOURCE flowMode` still overrides for its tank. Do not hardcode resource names.
   **Do not touch electric charge.** It stays on 040's `ElectricalSystem` pool. RCS keeps its
   vessel-wide monopropellant drain.
5. Tests, then **stop and report.**

Acceptance:
- [ ] After press 1 only the tanks below the decoupler drain. When they are empty, thrust stops even
      though the upper tank still has fuel
- [ ] A core plus a radial booster drain independently, and one running dry leaves the other burning
- [ ] A vessel without ownership data behaves as before
- [ ] RCS monopropellant drains across decouplers; a solid engine drains only its own part
- [ ] Electric-charge battery levels are identical to before Phase B (regression test)
- [ ] 9 of 9 shipped resource definitions give the expected mode

## Phase C — gimbals, plumes, save, estimates

1. `BuildGimbalMounts`: activated engines only, with the total equal to the combined thrust.
2. A per-part "engine running" flag on the render part snapshot, used by `PartVesselRenderer` for
   `UpdateEffect`. Unity code must be C# 9, and the script is compile-checked per `CLAUDE.md`.
3. `FlightVesselSnapshot` round-trips the activated set. A save without it infers `istg > CurrentStage`.
4. `BurnEstimate` and the HUD fuel fraction use the active groups' feed tanks. If that is too
   invasive, keep them vessel-wide and add a `known-bugs.md` entry.
5. `known-bugs.md`: the stage-0 counter ambiguity and the single-propellant limitation. Update
   `00-project-plan.md`. Run the tests and sync the plugins. **Stop and report.**

Acceptance:
- [ ] Gimbal mounts exist only for activated engines and sum to the combined thrust
- [ ] Plume flags match the burning engines at each staging step
- [ ] Save round-trip works, and old-save inference is tested
- [ ] Every test passes, the plugins are synced, and the Unity script compiles

## Notes

- Never compare doubles with `==`; use epsilon helpers.
- No `UnityEngine` in `sim/`. No trademarks in identifiers or prose.
- Leave all changes uncommitted.
