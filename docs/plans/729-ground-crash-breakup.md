# 729 Ground crash breaks the craft apart (debris with their own physics)

**Status:** phase 1 implemented on branch `729-crash-breakup` (owner go-ahead 2026-10-29), not merged; phases 2 and 3 not started (see "Outcome, phase 1"). **Origin:** backlog stub `ground-crash-breakup` (from plan 727, owner report 2026-10-28: the stock `Aeris 4A` hit the ground, exploded, and every part stayed where it was, whole). The stub is deleted by this plan.

## Goal
A crash on the ground looks and behaves as in the original: each part hit harder than its `crashTolerance` is destroyed with an explosion, a joint carrying more than it can bear breaks, and what survives comes apart into separate pieces that fly on with the speed they had, tumble, bounce, slide and come to rest on their own. A pile of wreckage settles and then costs almost nothing.

## Problem (read from the code at origin/main 68b922e3, not yet measured in a run)
- **`Total` keeps the vessel whole.** `DemoFreePlaySession.ApplyImpactResult` sets `IsCrashed`, `PinToRadius` and returns: no part removed, one fireball (plan 480), one frozen vessel. `ImpactResolution.Resolve` (`sim/Physics/ImpactResolution.cs`) only knows the layer cascade: a fast flat crash reaches every part, so the result is `Total`.
- **`Partial` splits, then freezes.** `World.RemoveParts` drops the destroyed parts and splits by tree connectivity; every piece goes through `HoldPieceOnSurface` (`World.SetLandedBodyFixed`, zero velocity). `LandDebris` (`DemoFreePlaySession.Debris.cs`) does the same for debris.
- **Debris has no ground response.** `StepDebrisInBubble` is a point mass with gravity and per-part drag (plan 608 adds a stored turning rate and aero torque) that stops at the first sub-step whose CoM is at its rest radius (`PieceClearance`, plans 065/095) and reports `touchedDown`. No bounce, friction, slide, or tumble onto a slope.
- **Joints do not break from impact.** The stub says `breakingForce`/`breakingTorque` are read by no sim code; that is out of date: `data/Robotics/RoboticReader.cs` reads them and plan 503 (`DemoFreePlaySession.ServoDynamics.cs`, `sim/Robotics/JointDynamics.cs`) breaks an overloaded *servo* joint ([H] units kN and kN m, times `jointBreakForceFactor`/`jointBreakTorqueFactor`, 50 in `Physics.cfg`). Ordinary attachment joints are never judged.
- **Wheels and legs** keep `GroundContactDynamics` (plan 068) for a landed craft; this plan does not replace it.

## What the install data gives, and what does not
| Quantity | Source | Label |
|---|---|---|
| `crashTolerance` per part (m/s) | part cfg, `PartCrashTolerance` (fallback exists) | [C] read; its exact use in the original (closing vs normal speed) [P] |
| `breakingForce`, `breakingTorque` | part cfg (read for servos only today) | [C] keys present; units kN / kN m [H]; use as an attachment limit for non-servo parts [H] |
| `jointBreakForceFactor`/`jointBreakTorqueFactor` | `Physics.cfg` (50, 50) | [C] values; meaning for plain joints [H] |
| `maxTemp`, `skinMaxTemp` | part cfg | [C]; overheat explosions already exist (plans 234/626) |
| Restitution, friction, sleep thresholds, explosion sizes, impulse-to-joint mapping | not in data | [H], one named constants block, owner-tunable |

## Design

### 1. Per-part impact (phase 1)
Keep `ImpactResolution` as the "which parts fail" decision but stop letting it mean "the vessel is whole or gone":
- The destroyed set is as now. `Total` is no longer a branch that pins the vessel: every verdict goes one path: remove the destroyed parts (one explosion each, plan 480 `RecordDestruction`, at the part's own position), split, give every survivor motion. If nothing survives the vessel is removed as a wreck and the "Destroyed" flight-over report still fires.
- Parts not closing are not tested, as now. The layer cascade and `LayerBandMetres` (0.3, [H], tuned by plan 062) stay with their tests.
- **Explosion size.** A part with propellant (tanks, solid motors) gets a larger event scaled by stored propellant mass [H], carried in the destruction record the head already draws per part id. No blast damage to neighbours in phase 1; phase 3 may add a small radial impulse [H].

### 2a. Stiff joints with a little give (owner, 2026-10-28)
The original's joints bend a lot before they break; the owner does not want a wobbly rocket. So: **normal flight, staging, docking and robotics joint behaviour does not change at all** (no new compliance is ever applied outside a crash step). Under a crash load only, a joint gives a small elastic amount (a few centimetres or a few degrees [H, owner-delegated], damped within about 0.2 s [H], never visible as a wobble afterwards) and then breaks past a limit from `breakingForce` / `breakingTorque`. The give is a per-joint offset that exists only while a crash impulse is being carried and is zero again once it is damped; it does not enter the vessel's normal pose, mass, or inertia caches.

### 2. Joint breaking
- **Phase 1 rule (impulse per joint, [H]).** The contact impulse a stopped or destroyed part absorbed is passed up the attachment tree: the impulse a joint carries is the momentum change of the whole subtree on its far side (subtree mass times the velocity change it must undergo, from the contacting part's closing speed and the subtree CoM velocity via omega x r). Compare with `breakingForce * factor * contact duration` [H, fixed 0.02 s]; a part with no limit gets a default tied to its mass [H]. A joint over its limit breaks and the two sides become separate pieces. One O(parts) tree walk per impact.
- **Phase 2** replaces the one-shot estimate with the load the contact solver produces each step: a joint breaks the first step its carried impulse exceeds the limit, so a slow roll that stacks load can tear a tank off. Torque the same way with `breakingTorque`.
- New `World.BreakJoints(vesselIndex, jointIds)` next to `RemoveParts`, both sharing the connected-pieces split. Decoupler, docking and servo joints keep their own rules (plan 503 stays).

### 3. Pieces get motion (phase 1)
Each new piece starts with the linear velocity of its own CoM at the crash (primary velocity plus omega x r, plus a restitution-scaled push along the contact normal [H]) and the parent's turning rate (plan 608's stored body-frame rate). Nothing is held at creation: `HoldPieceOnSurface` becomes the end state, not the start. The controlled vessel continues if its survivor has a command part; otherwise (plan 727: no control without command) the largest survivor is what the camera follows.

### 4. Ground contact and rigid-body motion for debris (phase 2)
New pure sim class `DebrisContactDynamics` in `sim/Physics/` (no UnityEngine; style of `GroundContactDynamics`):
- **Contact points** from the existing hull: `SupportPointCache` / `VesselCollisionShape.SupportPoints` (plan 474) in the piece's body frame, against the terrain under each point (`SurfaceRadiusUnder`, elevation sampler). Broad phase: the piece's bounding sphere against the terrain height under its CoM (one sample), so a piece in the air costs one terrain query; per step only points within a margin are examined.
- **Response:** sequential impulses, six degrees of freedom: normal impulse with restitution [H 0.2, reduced at low impact speed so small bounces die], Coulomb friction [H 0.6, named constants like `WheelFrictionCoefficient`], position correction against sinking. Inertia from `MomentOfInertia.Compute`, cached per list lineage (plan 476: `PartListLineage.RootOf` unless a mass is read). Existing sub-step `PhysicsMaxStep`; sub-step to a maximum travel so a 100 m/s piece cannot tunnel.
- **Air:** plan 608 drag and aero torque unchanged; surface contact takes over below the contact margin.
- **Sleeping.** Linear and angular speed under thresholds [H 0.15 m/s, 0.15 rad/s] for 1.5 s [H] puts the piece to rest exactly as `HoldPieceOnSurface` does, flagged asleep, with zero per-frame cost (no solver, no aero). It wakes on a vessel collision, another piece landing on it, or a part/inventory change. A hard 20 s settle timeout holds any piece that never sleeps.
- Piece vs piece stays the linear `VesselPartCollision` push (plan 114): stacked wreckage is a known limitation [H].

### 5. Which pieces are kept
- Awake pieces inside the unpacked range are simulated; outside it, or asleep with the player far away, they are on rails/held as today (plan 064).
- **Limits [H]:** at most 24 pieces per crash (the smallest survivors under 5 kg total are deleted with an effect instead of becoming vessels); at most 32 awake unpacked debris at once (the oldest/farthest go held immediately); every piece despawns about 20 s after rest and at most 60 s after the crash, pieces under 10 kg at once after rest (the `LastDebrisLoss` path; section 8).
- Crew: a destroyed cabin keeps `RecordCrewLoss` (plan 626); a surviving cabin keeps its crew.

### 6. Effects and sound (Godot head)
`DestructionEffects.cs` already draws a destruction per part id and the head owns sound. Phase 1: every destroyed part gets its own effect at its own position (today `Total` gives one), sized by mass/propellant, capped at 8 per frame [H] with the rest merged into the largest so a 600-part crash does not spawn 600 particle systems. Sound: one impact sound by closing speed and one explosion per effect through the existing hooks, using the clips plan 480 used (no new assets); harness runs stay `--audio-driver Dummy`.

### 7. Camera and flight-over dialog
The camera follows the controlled vessel; when it is destroyed it follows the largest surviving piece, else stays put. Switching to any piece works (pieces are vessels). The report keeps plan 727's rules (Continue to watch, no control without command); its text lists destroyed parts (`FormatImpactMessage`) and adds "N pieces remain". It does not wait for the debris to settle. `IsCrashed` is set only when the controlled vessel has no survivor.

### 8. Save/load of debris: none (owner, 2026-10-28)
Debris does not persist. Pieces despawn a short while after the crash or after coming to rest (about 20 s after rest, 60 s after the crash at most [H, owner-delegated]), and the awake-piece count is capped (below). Nothing is added to the save format and nothing goes to the tracking station. **A save made during that short window drops the pieces** (the saved vessel is the controlled survivor, if any; the loaded game has no debris, which is what it would have after the window anyway); a vessel the player switched to is a normal vessel and saves as today. Plan 064's held pieces and plan 608's stored rate are unchanged for the existing debris paths (staging, decoupling), which this plan does not touch.

### 9. Performance budget (plans 391/401/468/474/476/618)
Measured with `PERIAPSIS_FRAME_PROF=1`, `-harness crash -scenario big` (`tools/gen-big-craft.py`, 600 parts), `PERIAPSIS_QUALITY=0`, against a baseline worktree of `origin/main` run alternately:
- **Crash frame** (impact, tree walk, split, up to 24 pieces): at most 50 ms [H]. The split shares `PartBlockList` blocks (plan 476); pieces take the kept parts' support points from the parent cache (`new SupportPointCache(..., previous)`, plan 618); the walk reads arrays once; no per-piece scan of all parts.
- **Awake piece:** at most 0.1 ms per frame [H] (solver only on near-surface support points; airborne pieces cost the existing drag path); awake total capped.
- **Asleep piece:** zero per-frame work, and a node written only on change (plan 618).
- Caches keyed by `PartListLineage.RootOf` where no mass is read; `LapSet`, never `Lap` by name in a part loop; effects capped as above.

### 10. Tests and `-harness crash`
Sim tests (physics config, rotating ground body, real fuel density, `spawnOnPad`, per AGENTS.md "Writing a flight test"):
- A stack dropped between two tolerances destroys the weak parts, keeps the rest, and the destroyed parts are *removed* (count falls) even when the verdict used to be `Total`.
- Pieces move: a frame after the split each piece's speed is nonzero and equals the expected CoM velocity within 5 %; momentum is conserved up to the contact impulse.
- Joint under its limit holds, over it breaks, a limit-less part takes the default.
- Contact (phase 2): a box dropped on flat ground bounces to under e^2 of the drop height, slides to rest on friction at v^2/(2 mu g) within 15 %, sleeps; on a slope it slides or tumbles per the friction cone; a sleeping piece does no per-step work and wakes when hit.
- Save/load of awake and asleep pieces; determinism (two runs bit-identical).
- Regression: plans 062, 064, 068, 503, 608, 727.

`-harness crash` (`godot/Scripts/CrashCheck.cs`, wired like `WreckCheck`): `-craft "Aeris 4A" -scenario nose` (nose-in at 60 m/s on the runway: cockpit destroyed, wings and engine separate, awake pieces move, all asleep within 20 s in phase 2); `-craft "Kerbal X" -scenario tip` (tips over on the pad from a small push: the stack breaks at the weakest joint, pieces slide and tumble, settle); `-scenario big` (600 parts, the performance numbers). JSON through `HarnessJson.Serialize` with piece counts per second, awake count, effects spawned, hitches, checks; temp `-saves`/`-content-settings`, `--audio-driver Dummy`, low quality; PNG at impact and at rest.

## Phases
1. **Breakup and momentum (deliverable alone).** Remove the `Total`-keeps-whole branch; every verdict removes destroyed parts with per-part explosions; phase 1 joint rule; survivors become pieces with the right velocity and rate and land with the existing point-mass touchdown (a fall and slide, then held, no bounce); head effects with the cap, camera to the largest piece, report text; the impact/joint/momentum tests; `nose` and `big` scenarios. This alone fixes the owner's picture (explosion with whole parts in place).
2. **Rigid-body ground contact and sleeping.** `DebrisContactDynamics`, restitution/friction, sleeping and waking, awake cap and mass-floor deletion, solver-driven joint load, bounce/slide/slope/sleep tests, `tip` scenario.
3. **Polish.** Piece-vs-piece contact beyond the linear push if needed, sound tuning, performance pass against the budget, spec doc in `docs/` with [C]/[P]/[H] labels, `00-project-plan.md`. (Save/load of debris and tracking-station debris are dropped, see section 8.)

## File Changes Summary
| File | Change | Rationale |
|---|---|---|
| `sim/Presentation/DemoFreePlaySession.cs` (`ApplyImpactResult`) | Modify | one path for every verdict; no whole-vessel pin; pieces get velocity |
| `sim/Presentation/DemoFreePlaySession.Debris.cs` | Modify | `LandDebris` same path; contact stepping, sleep/wake, caps (phase 2) |
| `sim/Physics/ImpactResolution.cs` | Modify | return per-part closing speed and normal; keep cascade |
| `sim/Physics/ImpactJointLoad.cs` | New | phase 1 subtree-impulse walk and limits |
| `sim/Physics/DebrisContactDynamics.cs` | New | phase 2 contact solver |
| `SimWorld` (`RemoveParts`, new `BreakJoints`) | Modify | shared split, velocity inheritance |
| `sim/Presentation/DemoFreePlaySession.Destruction.cs` | Modify | per-part records with size; cap |
| `data/Parts/PartCrashTolerance.cs`, `data/Robotics/RoboticReader.cs` (or new `PartJointLimits`) | Modify/New | attachment limits for non-servo parts |
| `godot/Scripts/DestructionEffects.cs`, camera follow, `FlightReportView` | Modify | per-part effects, largest-piece camera, piece count |
| `godot/Scripts/CrashCheck.cs`, `Boot.cs`, `Harness.cs`, `HarnessDefaults.cs` | New/Modify | `-harness crash` |
| `tests/Periapsis.Sim.Tests/GroundCrashBreakup729Tests.cs` | New | tests above |
| `docs/plans/backlog/ground-crash-breakup.md` and its `README.md` row | Delete | moved into this plan |
| `docs/00-project-plan.md`, new spec doc | Modify/New | phase 3 |

## Implementation Order
Phase 1: (1) census part keys for attachment limits and record the [H] defaults; (2) `ImpactJointLoad` and `World.BreakJoints` with unit tests; (3) rewire `ApplyImpactResult`/`LandDebris` to the single path with piece velocity; (4) head effects, camera, report; (5) `CrashCheck` nose/big; (6) performance numbers against baseline. Stop and review. Phases 2 and 3 are separate branches off the merged phase 1.

## Verification
Both `dotnet test Periapsis.sln` result lines with counts (with `PERIAPSIS_KSP_INSTALL` set); `dotnet build godot`; sim builds for net8.0 and netstandard2.1; `-harness crash` scenarios; the regression list; a performance table (crash frame ms, per awake piece ms, asleep ms) against an `origin/main` baseline.

## Risk / Trade-offs
| Concern | Impact | Mitigation |
|---|---|---|
| Joint limits: no unit in the data, no use for plain joints | High | [H] labels, one constants block, tune by harness |
| A solver that jitters or never sleeps (slope) | High | speed hysteresis, hard 20 s settle timeout |
| A 600-part crash makes hundreds of vessels | High | piece cap, mass-floor deletion, effect cap, block-shared splits |
| Tunnelling at 100+ m/s | Medium | max travel per sub-step, position correction on hull points |
| Phase 1 changes what `IsCrashed` means | Medium | set only when the controlled vessel has no survivor; plan 727 control unchanged |
| Piece vs piece stays linear | Low | known limitation, phase 3 may revisit |

## Owner answers (2026-10-28) and my picks
All values below that are not in the install data are [H], owner-delegated: they only need to feel right, not match the original.
1. **Joint model: answered.** Stiff joint, small quickly damped give under crash load only, break past a limit from `breakingForce` / `breakingTorque` (section 2a). Normal flight unchanged.
2. **Persistent debris: answered, none.** Despawn after rest, max piece count; no save, no tracking station (section 8). My picks: at most 24 pieces per crash, 32 awake, pieces under 10 kg deleted at once after rest, the rest 20 s after rest, 60 s hard limit.
3. **Explosions: neighbours get hurt, modestly.** A tank's blast pushes neighbours within about 2 m with a small impulse and adds a little damage, never enough to chain-destroy a stack by itself [H]. Phase 1 may ship the visual first and the impulse second.
4. **Restitution 0.2, friction 0.6** (sliding), 0.05 rolling damping; sleep under 0.15 m/s and 0.15 rad/s for 1.5 s [H].
5. **Phase order: unchanged**, phase 1 alone is the first merge.
6. **Owner, 2026-10-29, after phase 1:** sliding along the ground breaks nothing unless the craft hits something while
   sliding (speed into the ground or an obstacle decides, never speed along it). Joints stay rigid until they break; the
   give of section 2a is dropped for now (also cheaper).
6. **Gear:** breaks like any part over its tolerance; plan 068 contact still handles survivable landings.
7. **Camera:** follows the largest surviving piece (by mass) automatically.

## Outcome, phase 1 (2026-10-29)
Built as designed in sections 1, 2 (phase 1 rule), 3, 5 (limits), 6 and 7, with these differences, found while measuring:
- **Gear absorbed a dive.** The wheel contact solver stopped a 130 m/s dive onto the gear in one step with nothing broken and no hull contact (the springs report no bottoming out): the stock plane stayed whole, which is the owner's 2026-10-29 picture as much as the `Total` pin was. A wheeled craft whose contact step takes more than 60 m/s^2 off its speed into the ground (`WheelStrikeDecelerationMetresPerSecondSquared`, `[H]`) now runs the cascade; if it finds nothing with the post-step turning rate (a dive spun the craft at hundreds of m/s at its wheels) it is judged again with the rate the craft arrived with. Landings that were fine stay fine (`RoofWheels115`, the hard-landing test).
- **The pieces leave with the arrival state** of the craft (the pre-step state in the wheel path), not the contact step's result (a suspension's rebound launched a rover 100 m up in the first try).
- **The controlled piece** is the heaviest piece that holds a command part, else the heaviest of all (owner answer 7); `World.RemoveParts` takes the command ids.
- **The stiff joint's give (section 2a) is not built.** Joints are rigid until they break, so no wobble can appear; a visible give has no consumer in phase 1 (a joint breaks the step it is overloaded). Left for phase 2 with the solver-driven load.
- **A crash's record keeps its parts list for a minute** (`NoteTouchdownSpeed`): the survivors settling afterwards used to overwrite `LastImpact` with a zero-speed touchdown.
- Not done: the 32-awake rule is a guard (oldest beyond it are put down), the neighbour blast (owner answer 3) and sound tuning (phase 3); the `tip` scenario and the contact solver are phase 2.

Measured (Debug editor binary, quality 0, install of the owner; `-harness crash`, `GroundCrashBreakup729Tests`):
| Case | Result |
|---|---|
| Aeris 4A, 150 m/s, 8 degrees, gear down | closing 23.5 m/s, 3 of 40 parts destroyed, 10 vessels, fastest piece 147.7 m/s two steps after, 8 pieces removed by 25 s, 1 vessel at 70 s, breakup 1.7 ms |
| same, gear up | closing 20.6 m/s, 2 destroyed, 12 vessels, 10 removed by 25 s, breakup 3.7 ms |
| 150 m/s, 60 degrees (gear up or down) | closing 131 to 137 m/s, all 40 removed, flight over, no whole wreck left, 9 explosion events (8 + the craft's) |
| 150 m/s, 30 degrees, gear up | 3 destroyed; most pieces destroyed again when they hit the ground at 40 to 90 m/s (the debris rule), 1 vessel by 10 s |
| 150 m/s, 15 degrees, gear down | closing 36 to 54 m/s but the gear (tolerance 50) is the stopping layer: nothing breaks. This is the cascade's own rule, unchanged; whether a skid at 150 m/s should be judged by more than the speed into the ground is for phase 2 |
| 601-part craft dropped upright (`tools/gen-big-craft.py`), 100 to 120 m/s | all parts removed, breakup 2.6 to 7.6 ms warm (23 to 26 ms the first time, JIT), whole step 17 to 48 ms (budget 50 ms `[H]`); at 95 m/s and below the pad legs and clamps survive and nothing breaks |
| launch of the 601-part craft, 30 s, `PERIAPSIS_FRAME_PROF=1` | session step 4.97 ms against 4.91 ms on `origin/main` (alternating runs; later runs were disturbed by other work on the machine, 7.7 to 12 ms either side) |
Regression: plans 062, 064, 068, 115, 503, 608, 727 tests pass; a normal launch and a hard-but-survivable gear landing run the breakup path 0 times, the long rocket's part poses are unchanged to the bit over 20 s of thrust.
