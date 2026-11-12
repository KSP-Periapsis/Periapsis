# 1618 Aerodynamic and structural stress: parts break off a rigid craft

**Status:** implemented 2026-11-12 (owner go 2026-11-12); see Outcome. **Branch:** `1618-aero-stress-breakage`.

**Owner request (2026-11-11), verbatim:** "Write down a plan for physics to check aero-stresses on parts so they can break off. I want it to be somewhat realistic, but also not act like a wet noodle like the original".
**Owner addition (same day), verbatim:** "Like with the future fuel check it should be on its own thread in physics".

## Goal

A wing pulled to high angle of attack at high dynamic pressure tears off; a fairing or an unshielded part torn by re-entry air goes; a stock craft flown normally (a gravity turn, a plane at cruise, a gentle re-entry behind a heat shield) never loses a part. The craft never bends or wobbles: it stays the rigid body it is today, and the stress is computed from the rigid craft's forces, not from a spring joint.

## What exists today (read at origin/main b28f7a65, not measured in a run)

- **The craft is one rigid body.** The flight integrates one state per vessel (`sim/Physics/FlightSession.cs`, `PoweredPhysics.cs`); parts are poses in the assembly frame (`CraftAssemblyPart`, `sim/Craft/CraftAssembly.cs`). No per-part joint dynamics except servos (plan 503: `sim/Robotics/JointDynamics.cs`, `DemoFreePlaySession.ServoDynamics.cs`, which already breaks an overloaded servo joint with `breakingForce`/`breakingTorque` times `Physics.cfg`'s `jointBreakForceFactor`/`jointBreakTorqueFactor` (50) times `JointConstants.BreakingScale`).
- **Parts already break or detach by:**
  - impact: `PartCrashTolerance` (`data/Parts/PartCrashTolerance.cs`, fallback 9 m/s), `ImpactResolution`, and plan 729's joint walk `sim/Physics/ImpactJointLoad.cs` (load = far-side momentum change, limit = child `breakingForce` kN x joint factor x 0.02 s; parts without the key get a per-tonne default). Pieces leave via `DemoFreePlaySession.CrashBreakup.cs` (`RemovePartsAfterImpact`, `LaunchCrashPiece`) and `World.RemoveParts` (`sim/World/World.cs:2435`), which splits by tree connectivity.
  - heat: `DemoFreePlaySession.Thermal.cs` `ApplyOverheat` / `ApplyLoopOverheat`.
  - deployables in air: `sim/Craft/DeployableBreakage.cs` (extended panels/antennas/radiators break above `impactResistance` kPa of dynamic pressure, [H] unit) and legs/wheels by load (`sim/Craft/PartBreakage.cs`, plan 430/433).
  - decouplers: `PartActions.DecoupleAtPart` (`sim/Presentation/PartActions.cs:1096`), separation bookkeeping `RecordSeparatingPieces` in `DemoFreePlaySession.cs`.
  - `data/Parts/PartJointLimits.cs` (plan 729) reads `breakingForce`/`breakingTorque`, unit [H] kN / kN m.
- **Aero is per part already.** `sim/Aero/VesselAeroSampler.cs` sums drag cubes (`DragCubeSampler`), lift (`LiftingSurfaceSampler`, `ControlSurfaces`), body lift and occlusion (`DragOcclusion`) per part, with a `Parallel.For` path above 128 parts (`ParallelPartThreshold`, chunks of 48) that is bit-equal to the sequential sum; `VesselAeroBreakdown` can already record each part's force and torque (`PartAeroBreakdown`), but today only as a debugging sink that forces the sequential path.
- **Struts** are `CraftAssemblyPart.StrutTargetInstanceId` (plan 336); they are drawn and counted but carry no load (the craft is rigid anyway).
- **Related plans:** 336 (struts), 430/433 (part breakage), 503 (servo joint break), 729 (crash breakup), 1485/1494 (physics tick and rate reasons), 618/474/476 (caches keyed per part list). Backlog: `threaded-fuel-drain.md` (the owner's in-tick threading idea this plan shares). `known-bugs.md`: nothing about aero stress or joint failure.

## Install data (stock `GameData/Squad/Parts`, 359 `.cfg` files)

- `breakingForce` and `breakingTorque`: 126 of 359 files (always together). Values: 50 (43), 200 (39), 300 (19), 150 (9), 100 (5), 400 (3), 80 (2), 20 (2); the rest above 400 up to 2048 [P, from plan 729's census].
- Lifting/control surfaces: 59 files, only 18 of them with `breakingForce`. So a wing's strength must come mostly from a default.
- `crashTolerance`: 357 of 359 (mode 12, then 7, 8, 50, 15, 6 m/s). `maxTemp`: 356 of 359.
- No attachment-node size is read for strength yet; node size (0..4, the `node_stack_*` 7th value) is in the configs and parsed by the editor.

## Approach

### 1. Loads, computed on the rigid craft (no wobble)

Each tick, after the forces of the tick are known, for every attachment joint (child part -> its parent) compute the load the joint must carry to keep the subtree beyond it moving with the rigid craft:

`F_joint = sum over subtree (m_i a_i - F_ext,i)` and `M_joint` the same about the joint point, where `a_i` is the rigid-body acceleration at the part (`a_cm + alpha x r + omega x (omega x r)`) and `F_ext,i` is the part's aero force, thrust and gravity. Gravity cancels against the free-fall part of `a`, so only the "felt" load remains.

Split into axial (tension/compression along the node axis), shear (across it), and bending moment (moment about axes across the node). Torsion is folded into bending [H].

One sweep from leaves to root over a cached post-order (children before parents) accumulates each subtree's mass, mass moment and external force/moment: O(parts) per tick.

### 2. Strength

`limitForce = baseForce(child) x Physics strength multiplier`, `limitMoment = baseTorque(child) x multiplier`, with:
- `baseForce` = `breakingForce` (kN) when the part has it, else a default from the joint's node size (a table, e.g. size 0: 30 kN, 1: 120, 2: 400, 3: 900 [H]), with a floor from the child's mass (as plan 729) for radial attachments (node size from the parent's surface node, default size 1 [H]).
- `baseTorque` = `breakingTorque` (kN m), else `baseForce x reference arm` (node diameter) [H].
- A documented global scale `StressScale` [H] chosen so that the tuning rows below hold, and the owner setting `Structural strength` (0.5x, 1x, 2x, 4x, Off). Off skips the pass entirely.
- The failure test is an interaction, not three separate limits: `(axial/Fa)^2 + (shear/Fs)^2 + (bending/Mb)^2 > 1` held for N consecutive ticks (N = 3 [H]) so a one-tick spike (a stage press, a contact) does not break a joint. Compression gets 2x the tension limit [H].

**Not a wet noodle:** the craft does not flex; strength is set so that the stock craft list in the acceptance rows survive normal flight with a margin of at least 2 [H], and a wing at 15 degrees AoA past about 50 kPa (plane) goes [H to tune].

### 3. Struts

A strut is a second load path between its two parts. The subtree load at a joint is shared with every strut whose ends straddle that joint (one end in the subtree, one outside): each such strut takes a share by stiffness (equal share per path [H]), capped by its own `breakingForce`. A strut over its cap breaks first (removed, its share returns to the joint). The straddle set per joint comes from the cached topology (Euler-tour intervals: a strut straddles a joint iff exactly one end's index is in the joint's subtree interval). An autostrut-like option is out of scope (open question 5).

### 4. Breaking

When joints fail in a tick, the main thread at the fixed apply point (below) cuts them in index order and hands the cut set to the same split path plan 729 uses (`World.RemoveParts` style split by connectivity; destroyed set empty, cuts given), and the new pieces go through the existing separation bookkeeping (`RecordSeparatingPieces`, so the broken piece is exempt from colliding with its parent for the usual window) and become debris vessels (plan 729/608 debris stepping). Each new piece keeps the rigid-body velocity of its part points (plus `omega x r`). A small spark/crack effect and a flight log line ("Left wing tore off at 48 kPa") [owner choice]. A fairing torn off becomes its panels' existing jettison path if it has one [P].

Re-entry: unshielded parts already overheat via `ApplyOverheat`; this plan adds the aero load on them (a fairing at high q and AoA fails structurally). No new heat rule.

### 5. Threading (owner requirement)

The stress pass runs on a worker thread **inside** the physics tick, shared design with `backlog/threaded-fuel-drain.md`:

- **Snapshot.** When the tick's forces are final (after the aero sample and the thrust/gimbal resolve, before the integrator writes the new state), the tick fills an immutable `StressInput` struct of arrays: per part mass, CoM position in the vessel frame, aero force and torque (from the aero sampler, made to always write per-part results into a preallocated array, not the debug breakdown), thrust force/point; the vessel's `a_cm`, `alpha`, `omega`; and a reference to the cached `StressTopology` (post-order, parent index, joint point and axis, limits, strut straddle lists). Arrays are pooled per vessel, two buffers swapped per tick, no allocation per tick.
- **Parallel with it:** the rest of the tick on the main thread: integration of the state, thermal step, resource drain (and, once that plan lands, the threaded drain's own workers), debris stepping. The pass itself is one task per vessel in atmosphere/thrusting (vessels are independent); within a vessel the sweep is sequential (it is a single O(parts) dependency chain; at 600 parts it is tens of microseconds [H, to measure]).
- **Join point:** one fixed point at the end of the tick, after integration and before "apply structural events" which runs just before the existing staging/decouple application of the next tick boundary. The tick waits on the task there; break decisions are applied on the main thread in fixed order (vessel index, then joint index).
- **Determinism:** the pass reads only the snapshot (no shared mutable state), sums in the fixed post-order, and the hysteresis counters live in the per-vessel result written only by that vessel's task; so the result is bit for bit the single-threaded result. A setting `PERIAPSIS_STRESS_THREAD=0` runs it inline, and a test runs both and compares bitwise. Per AGENTS.md's bit-equal rule, the topology cache built by follow (a servo move, plan 474) must equal a fresh build; it joins `VerifyPoseCaches`.
- **Shared with fuel drain:** a small `TickWorkers` helper in `sim/Physics` (start N tasks with snapshots, join at a named point, inline fallback, profiler scopes `stress-wait`) that the fuel-drain idea can use later.

### 6. Performance and when it runs

- Topology (`StressTopology`) is keyed on `PartListLineage.RootOf(list)` (structure only), with joint points following pose changes via `FollowPoseChange` (plan 474). Masses come from `MassOf` (plan 476); no rescan of the part list.
- It runs only when the vessel is in atmosphere (dynamic pressure above 0.5 kPa [H]), thrusting, or under player input/rotation that the rate selector already flags; on rails or in vacuum coast it does nothing. It adds no reason of its own to `PhysicsRateSelector` (it is not a feedback loop).
- Budget: see 6b (hard criterion); measured with `PERIAPSIS_FRAME_PROF=1` scopes `stress-snapshot`, `stress-wait`, `stress-apply`, against a baseline worktree.

### 6b. Performance is a hard acceptance criterion (owner, 2026-11-11)

Owner, verbatim: "It is very important for this to not cause any serious reduction is performance".

Design rules:
- **Skip entirely** when dynamic pressure is under 0.5 kPa [H] and no engine thrusts and no player rotation input: no snapshot, no task.
- **Reduced rate when margins are large (never under physics warp, see Owner decisions):** a joint whose last margin is above 3x [H] is re-checked every 5th tick [H]; only joints under that run every tick. A whole vessel whose worst margin is above 3x runs the pass every 5th tick. A change of part list, a stage press or a jump in q or g by more than 20 % [H] forces a full pass that tick.
- **Flat arrays, not dictionaries:** every per-part and per-joint value is an index into pooled arrays; no LINQ, no closures, no boxing in the sweep.
- **Topology cached by `PartListLineage.RootOf`**, poses followed (plan 474), masses from `MassOf` (plan 476).
- **Zero allocation per tick** (snapshot buffers pooled and double-buffered, task object reused).

Budget (measured, not guessed):
- On `tools/bench/CPU Test 600 v23_5.craft` (601 parts) and the stock `Aeris 4A`, in a launch/climb (`-harness launch`, `PERIAPSIS_FRAME_PROF=1`, also `=alloc`) and `pad-idle`, baseline worktree of `origin/main` with only profiler files copied in, run alternately with the branch (plans 391/401/1487 rules; under 15 % between runs is noise, repeat and compare ratios).
- Main-thread added cost (`stress-snapshot` + `stress-wait` + `stress-apply`) under **0.1 ms per tick** mean at 601 parts, under 0.03 ms on the stock plane; `stress-wait` near zero (under 0.02 ms mean: the task finishes before the join).
- **Zero bytes allocated per tick** by the pass (alloc profile).
- No new hitch: `framesOver50msAfterWarmup` and `frameTimeMaxAfterWarmupMs` not worse than baseline beyond noise.
- **If missed:** the branch does not merge. First profile and cut (rates, skips, sweep); if still over, the pass runs only for joints flagged near-limit plus a full pass at 10 Hz; if that still misses, report to the owner with the numbers before any other compromise.

### 7. UI

- **Stress overlay** in the tool rail (`OverlayRegistry.Register`, per AGENTS.md): parts tinted by the worst joint margin (green to red), sampled at about 10 Hz from the last result.
- **Warning:** a HUD warning like `HeatWarning.cs` ("Structural load high") when any joint passes 80 % of its limit; a G-force and q readout tooltip [owner choice].
- **Difficulty option:** `Structural strength` in game settings (Off/0.5/1/2/4), Off by default in sandbox? (open question).

### 8. Tests and harness

- Unit (no install): a two-part beam with a known lateral force gives the analytic shear and moment; a free-falling craft has zero load; a spinning craft gives `m omega^2 r` tension; a strut halves the load; the threaded and inline runs are bit-equal; the follow and rebuilt topology are equal.
- Install-backed: stock `Aeris 4A` at 300 m/s level and in a 4 g pull survives; a wing at 20 degrees AoA at 600 m/s low altitude tears off; `Kerbal X`-class stock rocket's gravity turn (existing ascent fixture) keeps every part; a fairing at 90 degrees AoA at high q goes.
- Harness `-harness aero-stress` with two cases: `rip` (a plane pitched hard at high q, photo after the wing leaves, JSON with the joint, load and limit) and `ascent` (stock rocket to 40 km, zero breaks, worst margin recorded).

## Owner decisions (2026-11-11, answers to the open questions; not approval to implement)

Owner, verbatim: "regarding loads, yes all sounds good except for "1x in every mode", all physics warp will need full physics".

1. **Strength scale:** stock craft keep a margin of at least 2 in normal flight; wings tear at about 15-20 degrees AoA at roughly 40-60 kPa.
2. **Loads:** aero + thrust + inertia.
3. **Debris:** broken pieces become normal debris vessels.
4. **Default:** on by default, stored per save (difficulty setting).
5. **Autostrut:** struts only for now; an autostrut-like option later (backlog stub).
6. **UI:** stress overlay + warning at 80 % of a limit + a small q / G readout.
7. **Persistence:** a joint breaks after 3 consecutive physics ticks over its limit.

**Physics warp gets full physics (the exception).** The earlier question 4 offered "On at 1x in all modes", which read as if every mode, warp included, could take the same cheap path; the owner rejected that wording. Decision: while physics warp is active the stress pass runs at full fidelity: every physics tick (each of warp's extra ticks checked, not one per frame), every joint, with section 6b's large-margin skip and every-5th-tick reduced rate turned off. The 3-tick persistence counts physics ticks, so at 4x warp a joint can break within one rendered frame. The skip when there is no load at all (vacuum, no thrust, no input) still applies. Rails warp has no physics and no check.

**Budget addition (section 6b):** a physics-warp case: 4x physics warp on the 601-part bench craft climbing through atmosphere (q above 10 kPa), branch vs baseline worktree. Per tick still under 0.1 ms main-thread added (so under about 0.4 ms per frame at 4x), join wait under 0.02 ms per tick, zero allocation, and no change in `PhysicsTicksStretched`/`PhysicsTimeSlowed` against baseline in the same run (the pass must not make warp drop its rate).

## Outcome (2026-11-12)

**What landed.**
- `sim/Physics/JointStressSolver.cs`: `StressTopology` (parent, post-order, Euler intervals, limits, struts across each joint; built once per part-list lineage, holds no pose or mass, so a servo move does not touch it and `VerifyPoseCaches` has nothing to follow), `StressFrame` (pooled snapshot), `StressResult` (ratios, 3-tick counters, breaks) and `JointStressSolver.Solve` (one leaves-to-root sweep, no allocation, fixed order). Joint point = midway between the two part centres, axis parent to child, torsion folded into bending, compression 2x tension, all `[H]`.
- `sim/Physics/TickWorker.cs`: the reusable in-tick worker (thread-pool work item, `ManualResetEventSlim` join, inline with `PERIAPSIS_STRESS_THREAD=0`). The backlog's threaded fuel drain can use it.
- `sim/Aero/AeroPartForces.cs` + `VesselAeroSampler`: each part's aero force and moment written in place (sequential and parallel paths; the vessel sums are not changed). The session sets it as the thread's ambient sink around `AdvancePowered`.
- `sim/Presentation/DemoFreePlaySession.Stress.cs`: the snapshot is taken right after `AdvancePowered` (aero + thrust per live engine, felt acceleration from the snapshot's own force sum, `alpha` from the tick's change of angular velocity), the worker runs beside the rest of the tick, and it is joined at the end of `StepPowered`; failed joints are cut through `SplitAtParts` (debris, separation bookkeeping) with a `#PERI_msg_joint_broke` message. Every physics tick is checked, physics warp included (`StepPowered` runs once per tick); no reduced rate exists. Skipped when landed, clamp-held, crashed, or when q < 0.5 kPa and no thrust.
- `data/Parts/PartJointStrength.cs`: base strength = `breakingForce`/`breakingTorque` when the part has them (not under 40 kN per tonne of the part), else by the smaller node size (30, 80, 200, 400, 700 kN for sizes 0 to 4) not under 40 kN per tonne the joint holds (the part and everything beyond it). Limit = base x `StressScale` (24, `[H]`) x the difficulty's `StructuralStrength`.
- `GameDifficulty.StructuralStrength` (`structuralStrength` in `game.json`, default 1 = on in every mode, 0 = off; option row "Structural strength" 0 to 400 % in Game Systems).
- Head: the "Structural load" overlay registered in the rail's Overlays tool (parts tinted green to red by their joint's ratio, 10 steps, shared materials; its detail line is the q / g / worst-joint readout), a "Structural load NN %  part" pill under the heat pill from 80 % of a limit (red at 100 %), and the drawn bend (below).
- Strings: 6 new keys in all seven languages (`#PERI_diff_structural`, `#PERI_msg_stress_text`, `#PERI_stress_warning`, `#PERI_ovl_group_flight`, `#PERI_ovl_stress`, `#PERI_ovl_stress_detail`).

**Owner additions of 2026-11-12, both done.** (1) "This is a game, not a simulator": the scale was raised until loose but plausible flying keeps every part with at least a 2x margin; only clearly abusive flying breaks (table below). (2) Joints visibly bend a little before they snap, but never in normal flight: the bend is presentation only (the sim stays rigid, nothing oscillates). Curve (`DemoFreePlaySession.BendAngle`): 0 up to 65 % of a joint's limit, then `2.5 deg x t^2` with `t = (ratio - 0.65) / 0.35`, held at 2.5 degrees from 100 %; a part beyond a chain of bent joints turns by at most 4 degrees in all. It is computed only on a tick whose worst joint is over 65 %; otherwise the dictionary is empty and the head looks nothing up. No visible flex in normal flight: every no-break case below stays under 65 %.

**Tuning rows** (`AeroStressFlightTests`, install-backed, each held 15 ticks of 1/30 s; peak = worst joint's load as % of its limit):

| Case | q kPa | felt g | peak | breaks |
|---|---|---|---|---|
| Kerbal X, max-Q full throttle, on prograde (9 km, 380 m/s) | 25.3 | 2.0 | 12 % (engine mount) | 0 |
| same, 10 deg off prograde | 25.3 | 1.8 | 12 % | 0 |
| same, 15 deg off prograde | 25.3 | 1.8 | 12 % | 0 |
| late, aggressive turn: 6 km, 400 m/s, 15 deg off | 44.6 | 1.7 | 18 % (Decoupler_2) | 0 |
| Kerbal X 70 deg off its path, 4 km, 450 m/s (abusive) | 74.6 | 6.1 | 146 % | 4 |
| Aeris 4A cruise, 5.8 km, 300 m/s, 3 deg | 25.8 | 0.8 | 4 % | 0 |
| hard pull, 2 km, 220 m/s, 12 deg | 23.2 | 4.0 | 21 % (wing) | 0 |
| very hard pull, 2 km, 200 m/s, 18 deg | 19.1 | 5.7 | 29 % (wing) | 0 |
| 30 deg at 400 m/s, 1 km (abusive) | 86.8 | 25.8 | 120 % (wing) | 4 |
| 35 deg at 450 m/s, 500 m (abusive) | 116.8 | 45.3 | 219 % (wing) | 5 |

Owner decision 1's first wording (wings tear at 15 to 20 degrees at 40 to 60 kPa) is relaxed by the later "game, not a simulator" instruction: during tuning, 20 degrees at 300 m/s, 1 km (49 kPa, 9 g) measured 66 % and kept its parts; with the final limits the plane tears at about 27 degrees at 87 kPa (harness below). The first scale tried (6) broke the plane at 18 degrees and 200 m/s (176 %), the wet-noodle feel to avoid.

**Harness.**
- `-harness ascent` (Kerbal X flown by the scenario's autopilot, branch): to 84.0 km, stage 3, 73 to 28 parts by staging, **0 breaks**, worst joint 34 % (Decoupler_2), 3,864 passes and 2,414 skipped ticks.
- `-harness aero-stress` (new; Aeris 4A held at 400 m/s, 1 km, 87 kPa, angle of attack raised 4 deg/s): first break at **26.8 deg** (both wing-root fuel tanks at 102 %, 23.7 g; then a fuselage section and both structural wings as the craft tumbled; 40 to 12 parts), `aero-stress-bend.png` at 90 % of the limit (drawn bend 2.2 deg), `aero-stress-rip.png` a second after the break (the cockpit and nose left; wings gone). The site was night side ("orbit" site, `-sun-elevation` did not apply there): the pictures are dark, the sun was not overhead.
- `-harness launch` on the 601-part bench craft (`tools/bench/CPU Test 600 v23_5.craft`, `PERIAPSIS_LAUNCH_STAGE_EVERY=2`): 0 breaks, worst joint 37 % (`decoupler1-2`). An earlier limit set (floor from the part's own mass only) broke four `decouplerRadialHDM` radial mounts there at 107 % (1.8 g, 0.1 kPa: a booster pushing on its mount); that is why the default floor counts the mass the joint holds.

**Performance** (`-harness physics-rate -rate-script launch`, 601-part bench craft, `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_LAUNCH_STAGE_EVERY=6`, 20 s, `PERIAPSIS_QUALITY=0`, no `--max-fps`; the vsync setting was left at the default, so these are ms per tick, not fps). Main-thread cost per tick that ran the pass:

| Run | passes / ticks | snapshot (air + topology + copy + start) | wait | apply | total |
|---|---|---|---|---|---|
| bench 1x | 232 / 600 | air 0.0005 + topology 0.013 (3 builds at stagings) + copy 0.011 + start 0.007 ms | 0.0014 ms | 0.0005 ms | **about 0.034 ms** (0.046 with the shared q lookup of every tick) |
| bench 4x physics warp | 784 / 1914 | 0.055 ms (whole scope over the passes) | 0.0009 ms | 0.0005 ms | **about 0.057 ms** |
| Aeris 4A runway take-off, 1x | 179 / 687 | 0.022 ms | 0.0011 ms | 0.0003 ms | **about 0.023 ms** |

- Budget: under 0.1 ms per tick at 601 parts (also under 4x physics warp), under 0.03 ms on the stock plane, wait under 0.02 ms: **met**. The first threaded version waited 0.030 ms a pass at 1x (the worker started after the burning set); starting it right after `AdvancePowered` made the wait 0.001 ms.
- Branch against a baseline worktree of `origin/main` (same harness driver edits copied in, run one after the other): 1x process time 6.23 against 6.13 ms a frame, 599 ticks each; 4x warp 1,897 against 1,931 ticks in 20 s, wall 23.92 against 23.78 ms a frame. Both differences are inside the 15 % noise rule (other agents shared the machine; a second 4x branch run gave 1,913 ticks).
- Allocation (`PERIAPSIS_FRAME_PROF=alloc`, 1x, 232 passes): the per-pass scopes (air, copy after the first, start, wait, apply) allocate 0 bytes; what allocates is the topology build once per part-list lineage (627 KiB over the run's three stagings), the frame arrays once (46 KiB, first pass) and about 33 KiB on the first ticks before the flight left the pad. `JointStressSolverTests.The_sweep_allocates_nothing` asserts 0 bytes for 100 sweeps of a 601-part craft.
- The sweep itself measures 88 to 94 microseconds for 601 parts on this (shared) machine, on the worker; it is fully hidden behind the rest of the tick.

**Tests.** New: `JointStressSolverTests` (10, no install: beam shear and moment against the analytic answer, no load without external force, thrust compression by mass share, `m omega^2 r` tension, a strut halves the load, break after 3 ticks and only consecutive ones, threaded equals inline to the bit on a random 601-part tree, no allocation, the bend curve) and `AeroStressFlightTests` (13 install-backed rows: the table above, Off turns it off, the session's threaded pass equals its inline pass to the bit).

**Not done or not verified.** Struts share the load but never break (owner: struts only stiffen). Rotor blades' own aero is not in the per-part forces (they are sampled as a set). Reaction-wheel and RCS torques are not applied per part (their effect reaches the joints through the measured angular acceleration). Debris vessels and other craft are not checked (primary only). The joint point and axis, the default table and the scale are `[H]`. The fps of the branch was not measured with vsync off.
