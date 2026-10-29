# 729 task: ground crash breakup (phase 1 first)

Read `docs/plans/729-ground-crash-breakup.md` for the architecture, the [H] labels and the open questions. Do not start until the owner approves (an explicit go-ahead); do phase 1 only, then stop before commit. Also read `AGENTS.md` (hard rules, performance plans 391/401/468/474/476/618, "Writing a flight test", harness rules) and `docs/plans/727-wreck-and-crash.md`.

## Read first
- `sim/Physics/ImpactResolution.cs`, `GroundContactDynamics.cs` (named-constants style), `SupportPointCache.cs`, `VesselCollisionShape.cs`, `MomentOfInertia.cs`.
- `sim/Presentation/DemoFreePlaySession.cs` (`ApplyImpactResult`, `TryResolveGroundContact`, the "Per-part crash tolerance (plan 062)" block, `BuildToleranceByInstanceId`), `DemoFreePlaySession.Debris.cs` (`StepDebrisInBubble`, `LandDebris`), `DemoFreePlaySession.Destruction.cs`, `DemoFreePlaySession.ServoDynamics.cs`, `sim/Robotics/JointDynamics.cs`.
- `SimWorld.RemoveParts` and its split; `data/Parts/PartCrashTolerance.cs`; `data/Robotics/RoboticReader.cs`.
- `godot/Scripts/DestructionEffects.cs`, `godot/Scripts/WreckCheck.cs` (the harness to copy), `tests/Periapsis.Sim.Tests/WreckNoControl727Tests.cs`.

## Implementation blocks (phase 1)
1. `sim/Physics/ImpactJointLoad.cs` (new): per-attachment limit lookup (`breakingForce`/`breakingTorque` times the physics factors, mass-based default when absent; all [H] constants in one named block) and the one-pass subtree-impulse walk returning joints over their limit. Pure, arrays read once, no per-part allocation.
2. `ImpactResolution`: also return per-part closing speed and contact normal; cascade and its tests unchanged.
3. `SimWorld`: `BreakJoints` next to `RemoveParts`, sharing the connected-pieces split; pieces take CoM velocity (parent velocity plus omega x r plus normal push) and the parent's turning rate.
4. `ApplyImpactResult` and `LandDebris`: one path for every verdict (no whole-vessel pin for `Total`); remove destroyed parts with one destruction record each (size from mass/propellant); piece cap and mass-floor rules; pieces not held at creation (existing touchdown, arriving with velocity). `IsCrashed` only when the controlled vessel has no survivor. Keep plan 727 control rules.
5. Head: per-part `DestructionEffects` with the per-frame cap and merge; camera follows the largest surviving piece; report text with the piece count.
6. `-harness crash` (`CrashCheck.cs`, wired in `Boot.cs`/`Harness.cs`/`HarnessDefaults.cs` like `WreckCheck`): `nose` (Aeris 4A, 60 m/s) and `big` (`tools/gen-big-craft.py`); JSON via `HarnessJson.Serialize`; `--audio-driver Dummy`; temp saves/settings; low quality.
7. `tests/Periapsis.Sim.Tests/GroundCrashBreakup729Tests.cs`: the phase 1 subset (per-part removal, pieces move and momentum, joint limit holds/breaks, determinism, regression of plans 062/064/727).
8. On finishing, update `docs/00-project-plan.md` with the numbers.

## Acceptance
- [ ] Both `dotnet test Periapsis.sln` result lines (Data and Sim) with counts (a project that fails to compile prints none).
- [ ] `dotnet build godot/Periapsis.Godot.csproj`; `sim/` builds for net8.0 and netstandard2.1.
- [ ] `-harness crash` nose: cockpit destroyed, several pieces, awake pieces have nonzero velocity a frame after the break, no whole-vessel pin.
- [ ] `-harness crash` big (600 parts): crash frame at most 50 ms [H], numbers against an `origin/main` baseline worktree in the plan Outcome.
- [ ] Plans 062/064/068/503/608/727 tests still pass.

## Notes
Own worktree, never the main checkout; set `PERIAPSIS_KSP_INSTALL` before `dotnet test` (otherwise about 200 tests return early); never `==` on floats; licence header on new files; no trademarks in names or text; no personal paths. Label every [H] constant and say where it came from. Targeted tests while working, the full suite once at completion.

## Owner decisions (2026-10-28), binding for the implementer
- Joints: stiff, with a small quickly damped give only while a crash impulse is carried (plan section 2a); normal flight, staging, docking and robotics joint behaviour must not change (a test compares a normal flight step before and after).
- Debris does not persist: despawn about 20 s after rest, 60 s hard limit, caps 24 per crash / 32 awake; no save format change, no tracking-station debris; a save in that window drops the pieces.
- Blast on neighbours modest (about 2 m, small impulse, never chains a stack alone); gear breaks like any part over tolerance; camera follows the largest surviving piece; restitution 0.2, friction 0.6. All [H] owner-delegated.
