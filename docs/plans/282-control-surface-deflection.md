# 282-control-surface-deflection.md — Control surfaces move on screen (both heads)

**Goal.** An aileron, elevon, rudder or flap turns about its hinge by the deflection the sim gives it, so a pilot sees the surface answer the stick and a wrong-way
surface (a sign or handedness slip) is visible at once.

**Diagnosis so far (2026-10-16, plan 278).**
- Neither head poses a control surface. The sim computes the command and the lift change (`sim/Aero/ControlSurfaces`, plans 112 and 176), and the snapshot carries no
  deflection angle per part; the Godot head (`PartPoseNodes`) poses gimbals, wheels and deploy clips only, and the Unity renderer has no control-surface code
  (`grep` for `ctrlSurf`, `ModuleControlSurface` in `unity/Assets/Periapsis/Scripts` finds only the harness).
- The owner's plan 278 report "ailerons deflect the wrong way" was not a deflection: the Godot head drew every part with a rotation about Y or Z the wrong way round (the
  craft's parts were not mirrored once, `GodotFrames.VesselPartTransform`), so the elevons hung at odd angles. That is fixed; there is still nothing that moves.
- What to build: a per-part deflection (radians, signed about the model's hinge) in `RenderPartSnapshot`, computed in the sim from the surface command and the surface's side
  (a mirror pair deflects in opposite senses for roll); a shared rule in `sim/Presentation/PartPoseRules` for the model-axis rotation about the hinge transform named in
  `ModuleControlSurface`; both heads pose it as they pose a wheel. A harness check must read the sense from the drawn nodes (as `turns` does for the craft): roll right
  raises the right aileron's trailing edge, and an independent oracle (the surface's own authored hinge axis) fixes which way is up.

**Done when.** Roll, pitch and yaw commands move the surfaces in both heads, in the sense a real aircraft's do, with a harness check on the drawn nodes that fails on a mirrored pair.

**Also in scope:** the known-bugs entry on the gimbal yaw display sense (plan 281): confirm with a drawn-node check whether the nozzle's
yaw swing matches the thrust direction the sim applies, and fix in the shared pose rule if not.

**Process (owner rule, 2026-10-16):** targeted tests while working; the full `dotnet test` and the regression list once at the end.

---

## Outcome (2026-10-16)

**Built.** `RenderPartSnapshot.ControlSurfaceDeflectionRadians` (the sim's angle-of-attack-sense deflection, mix and side already in it) and `ControlAxes` (the vessel's nose, pitch and yaw axes in the part's model frame).
`ControlSurfaceHinges` / `ModelFrames` (hinge = the transform's local X, found from the model; sign from the flow and lift normal) and `PartPoseRules.ControlSurface`; both heads pose it (`PartPoseNodes.ApplySurface`, `PartVesselRenderer` rigs).
A positive deflection moves the trailing edge toward minus the lift normal (a flap down adds lift up); derived in `ControlSurfaceHinges`, held by `GimbalSense282Tests`-style hand cases in `ControlSurfaceDeflection282Tests`.
A hinge found from geometry alone was ambiguous between flaps and all-moving fins; the install's 15 control-surface models turn about local X (propeller blades and the airbrake are not posed).

**Drawn-node numbers, Aeris 4A on the runway, trailing-edge movement up (m) at 0.9 s into the hold (Godot / Unity).** Roll right: right elevon +0.156 / +0.188, right StandardCtrlSrf +0.113 / +0.145, left elevon -0.147 / -0.175, left StandardCtrlSrf -0.108 / -0.135
(right canard +0.121 / +0.159, left -0.129 / -0.170), summed roll torque +2.44 / +3.02. Pitch up: aft elevons up on both sides (+0.105 to +0.149 Godot, +0.129 to +0.178 Unity), canards down (-0.12 to -0.17), pitch torque +2.57 / +3.24.
Yaw right: rudder trailing edge to the right +0.162 (Godot) / +0.263 (Unity), yaw torque +0.594 / +1.055. The craft itself answered (Godot): right wing dipped, nose up, nose right. With the right-hand surfaces turned the wrong way on purpose
(`-surfaces-fault right`, Unity `faultSide`) roll and pitch fail (roll torque +0.195, pitch -0.079; Unity roll +0.206, pitch -0.102), exit 1.

**Gimbal yaw finding.** The `[H]` was confirmed and was wider: with the old rule (turn about the node's own X then Y) the Kerbal X's central nozzle swung the wrong way in pitch and in yaw, the six radial nozzles fanned in and out
(tips +0.0195 / -0.0195 m for the same command), and the drawn torque had the opposite sign to the sim's (yaw -0.255 against +711,339 N m, pitch -0.255 against +716,282 N m). Fixed in the shared rule: the node turns about each control axis as it lies in its own frame,
by minus the angle (`PartPoseRules.Gimbal` with `PartControlAxes` and `ModelFrames`). After: all 7 tips move together (+0.0416 m central, +0.0195 radial), drawn torque yaw +0.940 / pitch +0.940 with the sim's +711,339 / +716,282 N m (same sign). Hand case: 200 random mountings,
the node delta carried back through the node frame and the reflection equals the sim's `R(yaw) R(pitch)` thrust deflection (`GimbalSense282Tests`). The Unity head uses the same rule (`ApplyGimbalAnimation`); its drawn gimbal was not measured live.

**Tests and regressions (run once, at the end).** `dotnet test Periapsis.sln`: Data 993 passed, Sim 2,710 passed (two Passed lines, 0 failed). Unity offline compile (net8.0, C# 9, real Unity DLLs) built. Godot, temp saves and settings, all exit 0: `turns` (yaw +0.6976, roll +3.8593, pitch +0.689, as plan 281),
`wheels` (steer error 0, spin within), `gimbal` (7 engines, 0.0 deg error against the new expectation), `mirror-parity` (aeris-top worst 1e-06 m, 0 wrong side), `launch`, `surfaces`, `gimbal-sense`. Unity via MCP: `SurfacesReport` on the Aeris 4A, PASS, fault run FAIL.
Not run: Unity gimbal drawn-nozzle measurement, Unity `launch`/`wheels`, the airbrake and propeller-blade surfaces (not posed), a pad launch of a craft with surfaces.
**Harness runs** used temp saves only (`periapsis-282-saves` in %TEMP% for Unity, per-run folders for Godot); the owner's saves were not touched.
**Fixes:** the known-bugs entry "Gimbal yaw: drawn nozzle swing vs the sim's thrust sense not measured" (deleted).
