# 1618 task: aerodynamic and structural stress breakage

Plan: `1618-aero-stress-breakage.md`. Open questions answered 2026-11-11 and folded in; do not start until the owner approves.

## Blocks

1. **Data:** `data/Parts/PartJointStrength.cs`: node size of each attachment (stack and surface), `breakingForce`/`breakingTorque` via `PartJointLimits`, default table by node size. Setting `Physics.StructuralStrength` (Off/0.5/1/2/4) in the settings file.
2. **Topology:** `sim/Physics/StressTopology.cs`: post-order, parent index, subtree intervals, joint point/axis, limits, strut straddle lists; keyed by `PartListLineage.RootOf`, pose follow via `FollowPoseChange`; joins `VerifyPoseCaches`.
3. **Aero per-part output:** let `VesselAeroSampler.Sample` write per-part force/torque into a preallocated array on both sequential and parallel paths (bit-equal to today's sum).
4. **Solver:** `sim/Physics/JointStressSolver.cs` (pure): snapshot in, per-joint axial/shear/bending and margin out, strut sharing, interaction test, hysteresis counters.
5. **Threading:** `sim/Physics/TickWorkers.cs` (snapshot, start, join, inline fallback via `PERIAPSIS_STRESS_THREAD=0`, profiler scopes); wire into the tick in `DemoFreePlaySession` (new partial `DemoFreePlaySession.Stress.cs`): snapshot after forces final, join before structural events applied.
6. **Breaking:** cut failed joints on the main thread, split through the plan-729 path, `RecordSeparatingPieces`, debris; flight log line.
7. **Godot:** stress overlay in the tool rail, `StructuralWarning` beside `HeatWarning`, settings option.
8. **Tests and harness** as listed in the plan section 8; `-harness aero-stress -case rip|ascent`.

## Acceptance

- Unit and install tests in plan section 8 pass; threaded == inline bitwise.
- Under physics warp every tick and every joint is checked (a test asserts the reduced-rate path is off); the hard budget includes the 4x physics-warp case (plan, Owner decisions).
- Harness `rip` shows a wing gone, `ascent` zero breaks with recorded worst margin.
- **Hard (owner):** plan section 6b budget met on the 601-part bench craft and the `Aeris 4A`, branch vs baseline worktree: main-thread added under 0.1 ms/tick (0.03 ms stock), wait under 0.02 ms, zero allocation per tick, no new hitches. Missed = no merge; follow 6b's fallback order.
- Quick tier green, 0 new warnings, `godot/` builds.
- `docs/00-project-plan.md` updated with numbers.
