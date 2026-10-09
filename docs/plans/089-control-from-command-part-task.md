# 089 task — thrust from the engines, control from the command part

Read `docs/plans/089-control-from-command-part.md` for full context. Also read before writing code:

- `AGENTS.md` (hard rules; C# 9 under `unity/Assets`; "Writing a flight test"; epsilon comparisons)
- `docs/23-axes-and-handedness.md` §1.1 and §2 (part pose → body: `(AssemblyToBodyBasis * LocalPose.Rotation).Rotate(v)`)
- `sim/Craft/ActiveEngines.cs`, `sim/Craft/CraftAssembly.cs` (`AssemblyToBodyBasis`, `AssemblyToBodyPosition`)
- `sim/Physics/PoweredPhysics.cs` (`Step`, `StepWithAttitude` thrust direction and gimbal deflection)
- `sim/Physics/FlightControls.cs` (`ControlTorque`, `TranslationForce`, `Forward/Up/Right`)
- `sim/Physics/FlightSession.cs` ~690-790 (the control call sites)
- `sim/Physics/StabilityHold.cs`, `sim/Presentation/NavReference.cs`
- `sim/Presentation/DemoFreePlaySession.cs`: powered step (~3960-4190), `MaintainHoldAttitude`, hold resolution
  (~1750-1770, ~2880-2890), navball snapshot (~1575-1620), the attitude-only `ControlTorque` call (~3014), and where
  `_thruster`/thruster groups are rebuilt
- `tests/Periapsis.Sim.Tests/RunwaySpawnAttitude088Tests.cs` (runway spawn fixtures), `GimbalEndToEndTests.cs`,
  `TestCraftHelper.cs`

## Block 1 — thrust axis (milestone 1)

- `ActiveEngines`: a pure static that returns the body-frame thrust axis of the active engines: normalised sum over
  active engines of (that engine's limited thrust) × `(AssemblyToBodyBasis * LocalPose.Rotation).Rotate(UnitY)`.
  Use the same engine selection/limit rules as `BuildThruster` (stock and demo engines; activated set; thrust
  limits). Return `Vec3.UnitZ` when there is no engine or the sum's length is below a small epsilon.
- `DemoFreePlaySession`: cache it alongside the thruster for the primary vessel (rebuild when the thruster is
  rebuilt). Dynamics path: `thrustDirectionOverride: att.Orientation.Rotate(axis)`. Kinematic path: the same with the
  kinematic attitude (today `_controls.Forward`).
- `PoweredPhysics.StepWithAttitude`: gimbal deflection rotates about a supplied pitch axis and yaw axis in the body
  frame (new optional parameter, e.g. the control frame quaternion; default identity = today's body X/Y). Keep the
  sign convention. Thread it through `FlightSession`.
- Tests (`tests/Periapsis.Sim.Tests/ControlFrame089Tests.cs`): rocket stack → +Z exactly; SPH-like engine rotated +90°
  about assembly X → body −Y; two opposed engines → +Z; a thrust-limited engine weighs less. Session test: an SPH-like
  craft (cockpit + tank + engine + wheels, each rotated so its +Y is assembly +Z, built like the 088 runway fixtures)
  on the runway, `physicsConfig`, real fuel mass, full throttle for ~3 s: horizontal speed grows and the vertical
  speed stays small (< 1 m/s), while a rocket fixture's thrust direction is unchanged.
- `dotnet test Periapsis.sln` green. **Stop and report** (do not commit).

## Block 2 — control frame (milestone 2)

- New `sim/Craft/ControlFrame.cs` (static): pick the control part (first part in list order with a `ModuleCommand`
  module in its definition — see how `data/Parts/CommandModuleData.cs` detects it — else part 0); compute its body
  forward; return `K` = shortest-arc rotation from body +Z to it (180° about body +X when antiparallel; identity when
  within ~1e-9). Small `Quat` helper if `Quat` has no from-to constructor.
- `DemoFreePlaySession`: cache `K` for the primary vessel; recompute when its part list changes (wherever thruster /
  wheel parts / drag occlusion are rebuilt on part-list change). Expose `ControlFrame` (Quat) and
  `ControlAttitude` (`EffectiveAttitude * K`) publicly for the harness.
- Control-law wrapper (one shared static helper, used at `FlightSession` ~706 and ~759 and `DemoFreePlaySession`
  ~3014): convert `AttitudeState` to control frame (orientation `q·K`, angular velocity `K⁻¹ω`), gimbal mount arms and
  RCS thruster positions/directions by `K⁻¹`, `holdAttitude` by `·K`; call `ControlTorque` unchanged; rotate every
  vector output back by `K` (`Torque`, `ReactionWheelTorque`, `GimbalTorque`, `RcsTorque`,
  `ResidualTranslationForce`). `TranslationForce` likewise (it takes an orientation: pass the control orientation and
  control-frame thrusters; its world force is frame-independent; rotate `CoupledTorque` back by `K`). Gimbal angles
  are control-frame and go to `PoweredPhysics` with `K` (Block 1 parameter).
- SAS: wherever `StabilityHold.TryResolve` is called, pass `orientation·K` and convert the returned target with `·K⁻¹`.
- Navball/HUD snapshot and `NavReference.Compute`: use the control attitude for vessel forward/up/right. Do not
  change `SimPresentationAdapter`'s vessel root forward/up (rendering is body frame).
- Grep `Forward` / `Rotate(Vec3.UnitZ)` readers in `sim/Presentation` and `sim/Physics` that mean "where the pilot
  points" (e.g. manoeuvre burn alignment readouts, docking alignment) and switch them to the control attitude. List
  what you changed and what you deliberately left in the report.
- Tests: `K` identity for the rocket and for a pod twisted 90° about its stack axis; SPH-like `K` maps +Z→−Y and
  +Y→+Z; no command part → root. Session tests on the SPH-like craft (airborne or orbital fixture with
  `physicsConfig`, `AttitudeDynamicsActive` asserted): pure `YawRate` input rotates the nose about the roof axis (roll
  ~ unchanged), pure `RollRate` rotates about the nose; SAS prograde hold ends with the **nose** (body −Y) aligned with
  prograde; navball snapshot pitch ≈ 0 for the plane level on the runway and ≈ 90 for the pad rocket. Existing
  rocket tests must pass unchanged.
- Add the control frame row to `docs/23-axes-and-handedness.md` §1 (one row + two sentences).
- `dotnet test Periapsis.sln` green. **Stop and report** (do not commit).

## Block 3 — harness (milestone 3)

- `PeriapsisHarness.FlightAxesReport()`: `K`, thrust axis (body, and world as up/east/north components at the
  vessel), control forward/up in the same terms, navball heading/pitch/roll.
- `PeriapsisHarness.TakeoffReport(double seconds, double throttle, double pitchAfterSpeed, double pitchInput)`:
  set throttle, step the sim synchronously in 0.02 s steps (follow `SettleReport`'s pattern), apply `pitchInput` as
  the pitch rate command once ground speed exceeds `pitchAfterSpeed`; every 0.5 s log time, ground speed, height
  above the runway, vertical speed, navball pitch/heading, gear loaded count, crashed.
- C# 9 only. After writing: grep the changed files for lines starting with `"` (broken string literals).

## Acceptance

- [x] Rocket stack: thrust axis +Z and `K` identity (tests)
- [x] SPH-like craft: thrust axis body −Y, `K` maps +Z→−Y (tests)
- [x] SPH-like craft on the runway accelerates horizontally under full throttle (session test)
- [x] Yaw/roll inputs rotate about roof/nose on the plane (session test)
- [x] SAS prograde points the plane's nose (session test)
- [x] Navball pitch ≈ 0 on the runway plane, ≈ 90 on the pad rocket (session test)
- [x] `dotnet test Periapsis.sln` green, no existing test changed without a stated reason
- [x] Harness methods compile (offline C# 9 compile or Editor positive check)
- [ ] Live: `Aeris 4A` takes off (blocked: no intake air, plan 091); `Kerbal X` unchanged (checked)

## Notes

- Never compare doubles with `==`; use an epsilon.
- Use `MassUnits` for any mass conversion; fixture tanks need real (stock) densities (AGENTS.md).
- Do not touch `Kerbal Space Program/`, and nothing outside the repo.
- Do not commit. Report what changed, the test counts, and anything you were unsure of.
