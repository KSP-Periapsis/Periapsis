# 046-stage-gated-engines.md — Only engines in fired stages burn, on their own stage's fuel

## Goal

An engine produces thrust only after the stage that holds it has been fired. On the launch pad,
throttling up does nothing until the first Stage press, which matches the original game's
behaviour and is intended. After that, only the engines of stages fired so far burn. They drain
only the tanks on their own side of any decoupler, and once they separate (plan 045) they stop
pushing the vessel. Thrust, mass flow, gimbal authority, plumes and estimates all agree on which
engines are running.

## Problem

### Observed symptom

With throttle up, every engine on the craft shows exhaust, whatever the stage. On `teststaging.craft`
(045 §Test craft) the upper engine (`istg` 0) plumes on the pad along with the lower engine
(`istg` 1) before anything has been staged. Fuel is drawn from any tank on the vessel.

### Root cause analysis

There is no notion of an *active* engine, or of which tanks an engine can reach.

1. **Thrust is one lumped thruster from the first engine in PART order.**
   `DemoEngineModule.TryCreateStockThruster` (`sim/Craft/DemoEngineModule.cs` ~235) returns a
   `SimpleThruster` for the first engine part in `craft.Parts`. `DemoFreePlaySession` stores it in
   `_thruster` at spawn (~1910) and on the two respawn paths (~2559, ~2651), and never rebuilds it
   on Stage or on a 045 split. So:
   - the thrust is available before any Stage press;
   - it depends on PART order: on `teststaging.craft` the vessel flies on the *upper* engine's
     numbers during stage 1;
   - a multi-engine stage flies on one engine's thrust (024 Risk table; comment at
     `DemoFreePlaySession` ~3293).
2. **The stage counter cannot express "stage 0 has fired".** Spawn sets
   `ResourceInventory.CurrentStage = maxIstg` (~1893). The Stage handler fires `CurrentStage` and
   then decrements it (~2000), and `Staging.ActivateStage` is a no-op at 0. After the last press the
   counter reads 0 whether stage 0 has fired or not. 045 already works around this by capturing
   `firedStage` before the decrement.
3. **Fuel feed ignores stages.** Every flight step drains with `ResourceFlowMode.AllVessel`
   (~3242, ~3357, ~3401), which takes any matching tank in list order. Tank `Stage` cannot fix this.
   Fuel tanks are `istg -1`, so they all default to stage 0 (`CraftResourceBuilder` ~133).
   `StagePriority` only reorders tanks, never excludes any, and is keyed to the off-by-one counter.
4. **Gimbal mounts come from every engine part** (`BuildGimbalMounts` ~3700–3760), fired or not.
5. **The renderer plumes every engine.** `PartVesselRenderer` (~815) uses the vessel-wide throttle
   for every entry in `exhaustMap`.

| | Before | After |
|---|---|---|
| Throttle up on pad, nothing staged | Thrust and every plume | No thrust, no plumes (press Stage to ignite) |
| After press 1 on `teststaging.craft` | Upper engine's numbers, both plumes | Lower engine only, on tank 4 |
| After press 2 (decouple and ignite upper) | Unchanged `_thruster` | Upper engine only, on tank 1 |
| Three engines in one stage | One engine's thrust | Sum of the three |
| PART order swapped | Different thrust | Same thrust |

## Solution

Three phases, each shippable on its own. Phase A fixes the critical bug: every engine burning at
once.

### Phase A — only fired engines burn (fixes defects 1–2)

- **Activated parts are explicit state.** Each world vessel gets a set of activated part instance
  ids, stored next to `AssemblyParts` on the world's vessel record. It is empty by default. The
  Stage handler adds every part whose `Stage == firedStage`, and does it *before* the 045 decoupler
  split. `DecouplerSplit` and `SplitVessel` give each child the ids of its own parts. The counter
  keeps its current meaning for tanks and the HUD. Engines just stop relying on it.
- **Thrust from the activated engines.** A pure static helper in `sim/Craft/` takes the assembly
  parts, the activated set and the catalogue. It sums max thrust and sums mass flow, so the
  effective Isp is F / (Σṁ·g₀). The propellant follows today's highest-ratio rule. If the engines
  disagree, it takes the propellant of the largest-thrust engine and warns. No activated engine
  means **no thruster**. `_thruster` becomes nullable, and `PoweredPhysics` already coasts on null.
  Every reader handles null: `ThrustForceNewtons` (~621), ~1246, ~1305, ~3132, ~3236, ~3306,
  ~3351, ~3395. Recompute after Stage, after a split, on spawn, on both respawns and on load.
- **Fallback.** If no engine on the craft has a valid `istg` (probe or synthetic test craft), all
  of its engines are activated at spawn.
- **Pressing Stage on the pad is the intended way to launch.** Harness, headless scripts or tests
  that throttle up without staging get a Stage step, and each one is listed in the report.
- In Phase A, fuel is still drained vessel-wide (`AllVessel`). That is acceptable for one phase and
  is fixed in Phase B.

### Phase B — engines drain only their own section's tanks (fixes defect 3)

- **Feed sections.** Cut the part tree (045 parent ids) at every decoupler edge still on the
  vessel. The same rule 045 uses decides which side a decoupler belongs to. Each component is a
  feed section. An engine may drain only the tanks whose `OwnerPartInstanceId` is in its own
  section.
- **Group engines by section.** The Phase A helper returns one thruster group per section that
  has activated engines: thrust, ṁ, propellant and feed tank indices. Normally that is one group.
- **Restricted drain.** `ResourceInventory` gets a drain and a drainable-mass query limited to a
  set of tank indices, and per-tank `NoFlow` is still honoured. `PoweredPhysics` takes the groups,
  in both the `Step` and `StepWithAttitude` paths:
  - the applied thrust is their sum, and each group drains its own tanks;
  - `t_fire` is the minimum over groups, after which the remainder coasts;
  - the next step rebuilds the groups, so a dry group drops out. This is accurate to one step.
- **Fallback.** Without tank ownership or parent ids (old saves, synthetic tests), the whole vessel
  is one section, i.e. today's behaviour.
- **Sections apply only to resources whose definition says so.** The shipped resource definitions
  (`GameData/.../Resources/ResourcesGeneric.cfg`, `RESOURCE_DEFINITION { flowMode = … }`) declare a
  vessel-level flow rule for each resource. The current code never reads it: only the per-part
  `RESOURCE` `flowMode` is parsed (`CraftResourceBuilder` ~203), and `STACK_PRIORITY_SEARCH` is
  not known to `ResourceFlowModeParser`, so it falls back to `AllVessel`. Measured tokens:

  | Resource | Definition `flowMode` | Phase B rule |
  |---|---|---|
  | LiquidFuel, Oxidizer | `STACK_PRIORITY_SEARCH` | Own feed section only (the rule above) |
  | MonoPropellant, XenonGas | `STAGE_PRIORITY_FLOW` | Whole vessel, decouplers do **not** block. Unchanged from today |
  | ElectricCharge | `STAGE_PRIORITY_FLOW` | Untouched. It goes through 040's pooled `ElectricalSystem` (`EcFlowMode.PoolOnly`), which already spreads the load across the craft |
  | IntakeAir, Ore | `ALL_VESSEL` | Whole vessel |
  | SolidFuel, Ablator, EVA propellant | `NO_FLOW` | Own part only (a solid booster burns only its own grain) |

  Parse the definition's token into the resource definition, and add `STACK_PRIORITY_SEARCH` to the
  parser as a new "section" mode. The feed-tank set for a thruster group is chosen by its
  propellant's mode. Nothing is hardcoded by resource name, because the rule comes from the data
  token. Where a per-part `RESOURCE` `flowMode` is present, it still overrides for that tank (for
  example `NO_FLOW` locks a tank). RCS keeps draining monopropellant vessel-wide.
- **Scope guard for electric charge.** Phase B must not change how charge is drained. If the check
  shows that the 040 pool does *not* spread consumption evenly across the craft's batteries,
  record that in `known-bugs.md` and fix it in its own plan, not here.

### Phase C — everything else agrees (fixes defects 4–5, plus save and estimates)

- **Gimbals.** `BuildGimbalMounts` considers only activated engines, and the total is the combined
  thrust. The 024 invariant is unchanged.
- **Plumes.** Add a per-part "engine running" flag to the render part snapshot (`BuildRenderParts`,
  the same place 039e added wheel values). It is true when the part is activated, it is in a
  firing group with propellant, and throttle > 0. `PartVesselRenderer` uses this flag. Unity code
  must be C# 9.
- **Save.** `FlightVesselSnapshot` round-trips the activated set. For a save without it, infer
  `istg > CurrentStage`. That is wrong only for vessels that have already fired stage 0; this is
  recorded.
- **Estimates.** `BurnEstimate` and the HUD fuel fraction use the active groups' feed tanks. If that
  proves too invasive, keep them vessel-wide and record the difference in `known-bugs.md`.

### Alternatives rejected

- *Derive activation from `CurrentStage`.* This fails for stage 0 (defect 2).
- *Start the counter at `maxIstg + 1`.* This touches tank staging, the HUD count and the 045 split
  all at once.
- *Use `StagePriority` for feed.* It orders tanks but never excludes any, and it depends on the
  broken counter.

## File Changes Summary

| File | Phase | Change | Rationale |
|------|-------|--------|-----------|
| `sim/Craft/ActiveEngines.cs` (new, next to `DemoEngineModule`) | A, B | New | Aggregation of activated engines; feed-section grouping in B |
| `sim/World/World.cs` | A | Modify | Activated-id set on the vessel record; partition it on splits |
| `sim/Presentation/DemoFreePlaySession.cs` | A, B, C | Modify | Stage activation; nullable thruster and recompute points; groups into physics; gimbals; estimates |
| `sim/Resources/ResourceInventory.cs` | B | Modify | Drain and drainable mass restricted to a set of tank indices |
| `sim/Physics/PoweredPhysics.cs` | B | Modify | Thruster groups with per-group feed; `t_fire` = minimum over groups |
| `sim/Presentation/SimPresentationAdapter.cs` (+ snapshot type) | C | Modify | Per-part engine-running flag |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | C | Modify | Plume from the per-part flag |
| `sim/Save/FlightVesselSnapshot.cs`, `sim/Save/FlightSave.cs` | C | Modify | Round-trip the activated set; inference for old saves |
| `tests/Periapsis.Sim.Tests/ActiveEnginesTests.cs` (new), session staging tests | A–C | New/Modify | See Verification |
| `docs/plans/known-bugs.md`, `docs/00-project-plan.md` | A–C | Modify | Stage-0 counter ambiguity, single-propellant limitation, completion |

## Implementation Order

Stop after each phase, report, and wait for approval before starting the next.

1. **A — red test.** Session test with the `teststaging.craft` fixture: pad, throttle 1 for 1 s,
   no Stage, so velocity and propellant are unchanged. Add a synthetic craft whose PART order is
   reversed relative to stage order.
2. **A — helper, World set, session wiring,** and fixes to callers that throttle without staging.
   Run `dotnet test` and `unity/sync-plugins.ps1`. **Stop.**
3. **B — restricted drain, feed sections and groups in `PoweredPhysics`,** with the Feed tests.
   **Stop.**
4. **C — gimbals, render flag and Unity plume, save, estimates.** Compile-check the Unity script
   per `CLAUDE.md`. **Stop.**
5. Manual Unity check, then update `known-bugs.md` and `00-project-plan.md`.

## Verification

- **Phase A (`teststaging.craft` and the reversed-order craft)**

  | Moment | Thrust (N) | Burning engines |
  |---|---|---|
  | Pad, throttle 1, no stage | 0 | none |
  | After press 1 | lower engine max thrust | part 5 |
  | After press 2 (split) | upper engine max thrust | part 2 |

  Two identical engines in one stage give 2× thrust at the same Isp. With Isp 250 and 350, the
  combined Isp is F / (Σṁ·g₀), not the mean. A single-engine craft staged once gives the same
  thrust and Isp as before.
- **Phase B.** After press 1 only tank 4 drains and tank 1 stays full. When tank 4 is empty,
  thrust is 0 even though tank 1 has fuel. After press 2 the upper engine drains tank 1. For a
  core plus a radial booster behind a radial decoupler, each drains its own tanks, and one running
  dry leaves the other burning.
  - RCS monopropellant still drains from tanks on both sides of a decoupler.
  - A solid engine drains only its own part.
  - An electric-charge regression test shows battery levels identical to before Phase B.
  - The resource-definition token is parsed correctly for all nine shipped resources (9 of 9).
- **Phase C.** Gimbal mounts exist only for activated engines and sum to the combined thrust. The
  activated set round-trips through a save, and an old save infers it. Plume flags match the
  burning engines in each row of the Phase A table.
- **Regression.** `dotnet test Periapsis.sln` is green and the 045 split tests are unchanged.
- **Unity (user).** On `teststaging.craft`, throttling up on the pad does nothing. Stage lights
  only the lower engine. When its tank runs dry it stops. The second Stage drops it and lights the
  upper engine.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Harness, headless or tests throttle without staging | Medium | Add Stage steps and list them (intended behaviour) |
| Many readers of `_thruster` assume it is non-null | Medium | A nullable type forces every site to be handled; the sites are listed above |
| Phase A still drains fuel vessel-wide | Low | Temporary; Phase B fixes it |
| Mixed propellants are reduced to one | Low | Warning plus a `known-bugs.md` entry |
| Old saves that already fired stage 0 infer the wrong set | Low | Documented |

## Future Enhancements

1. Per-engine thrust application point (torque from asymmetric thrust).
2. Mixed-propellant engines.
3. Engine shutdown/activate toggles, and flame-out effects.
4. Resolve the stage-0 ambiguity in the counter itself.
5. Per-engine atmospheric Isp curve.
