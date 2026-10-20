# Robotics step 6: rotors, rotor engines, propellers and blades

**Status:** DONE (2026-10-21, plan [`458`](../458-robotics-06-rotors-propellers.md); rules in `docs/39` section 5c). Roadmap: [`README.md`](README.md). Needs steps 4 and 5. The lift model is plans 168 (data point), 215 (blade curves) and 355 (flow at a turning part).

## Goal

A rotor plus blades makes thrust from the air, a rotor engine burns fuel and intake air to do it, a motor-driven rotor draws EC, the torque of turning the rotor acts on the craft and the brake works. A helicopter lifts and a propeller plane pulls, within the lift model's accuracy; the numbers are honest about what is `[H]`.

## What the data gives

- Rotor family (6 parts): `rpmLimit = 460`, `traverseVelocityLimits = 0, 460`, `maxMotorOutput` 20 / 70 / 400, `brakeTorque` 60 / 210 / 1200, `rotorSpoolTime = 150` (the unit is `[H]`: a time in seconds is not credible at 150; most likely the RPM-per-second rate or a gain), `rotationMatch = 0.009`, `angularPositionSpring = 1e-10`, `angularPositionDamper = 1000`, EC `baseResourceConsumptionRate 0.06` over `referenceConsumptionVelocity 460` at efficiency 0.75.
- Rotor engines (2): `maxMotorOutput` 150 / 550, `brakeTorque` 450 / 1650, efficiency 0.4, `LiquidFuel 0.01`, `IntakeAir 0.5`, an air intake (area 0.005, intake speed 75, `machCurve`) and an alternator that makes 0.4 EC/s in `roboticRotorMode`. docs/18 notes they carry no `ModuleEngines`; they are driven by the rotor module.
- Blades (9): `ModuleControlSurface` with `deflectionLiftCoeff` 0.00625 (small fan/propeller) to 1.6 (large heli), `ctrlSurfaceRange` 60 or 15 degrees, `actuatorSpeed`, `displaceVelocity = true`, `velocityOffset = -4.8, 0, 0` (small propeller), inline `liftCurve`, `liftMachCurve`, `dragCurve`, `dragMachCurve`. `[P]` (plan 215): evaluated with `Custom` curves for the four.

## Model

**Spin state.** Each rotor has `omega` (rad/s, signed by direction) and a spin angle. The rate equation: `I_rotor * d(omega)/dt = tau_motor - tau_brake - tau_aero - tau_friction`, with `I_rotor` from the blade parts on its moving side (step 4's composite), `tau_motor` bounded by `maxMotorOutput` and by the commanded RPM (`rpmLimit`), `tau_brake` by `brakeTorque` and the brake toggle, and `tau_aero` the blades' drag torque about the axis. The motor curve (`rotorTorqueCurve`) is a flag in the data, so the torque is flat up to the RPM limit `[H]` until observation 5 (spin-up time, torque).
**Reaction.** The motor's torque acts with opposite sign on the base through step 5's joint: the craft yaws against the rotor. A closed system test fixes the sign.

**Blades.** The blade is a lifting surface (plans 168, 215): at azimuth `psi` it meets the air at `v_air_rel + omega x r` (plan 355's term, with the rotor's `omega` as the link's own spin, plus the flow from `displaceVelocity`/`velocityOffset`, which is the original's way to offset the blade's airspeed `[H]`), lift and drag from the module's curves, deflection from the pitch command (`ctrlSurfaceRange`, `actuatorSpeed`).
- **Azimuth averaging.** No per-blade pose per step. For each rotor the blade force is the mean over K azimuth samples of one revolution (K = 8, a named constant; the test studies K) applied at the blade's CoL as a force pair on the rotor and the base, and a spinning blade set that is rotationally symmetric makes no mean side force. An unsymmetric set (one blade, or two) averages the same and reports the cyclic ripple as a vibration term the head may use (not simulated).
- **Visual.** The head spins the blades by the integrated angle; above a rate (about 15 rev/s) it shows the disc (a blurred fan) so there is no wheel effect; this is presentation only.
- **Gyroscopic.** The rotor's angular momentum `I omega` adds a term to the vessel's angular momentum: turning the base tilts the craft (precession) through step 5's coupling. Included when the plan's measurement shows an effect above 10 % on the stock rotor parts; otherwise documented as `[H]` and off.

**EC and fuel.**
- Motor draw: `baseResourceConsumptionRate * (omega / referenceConsumptionVelocity)` scaled by `1/efficiency` times the `RESOURCE` rate, plus the load term `[H]`; with an empty pool the motor stops (auto-shift rule) and the rotor spins down by drag and brake.
- Rotor engine: `LiquidFuel 0.01` and `IntakeAir 0.5` per unit of output `[H]`, the engine stops if the intake cannot supply (intake speed and `machCurve`, the existing intake rules from plan `24`), and the alternator makes 0.4 EC/s above a spin threshold `[H]`.

**Propellers.** A fan blade or propeller is the same blade with another curve; the pitch command is a part-window slider (and an action group) on the blade in the editor (step 3); constant-speed governing is not in the data and is out of scope.

## Checks

1. Rotor-engine spool: from rest to a commanded RPM follows the documented law; time to 90 % compared with the owner reading (observation 5) when it exists; until then compared to the `rotorSpoolTime` reading chosen, flagged `[H]`.
2. Torque and reaction: a closed system rotor at constant `omega` with no air: base reaction equals the motor torque to 1e-9; the brake takes `brakeTorque` and stops a rotor at the analytic time.
3. Lift: a ring of `mediumHeliBlade`s at 300 rpm in sea-level still air makes a thrust within 10 % of the reading (observation 5); lift-scale caveat from plan 168 (the known-bugs "lifting-surface lift scale" entry) is checked first so a reading gap is not blamed on the rotor.
4. Averaging: K = 4, 8, 16 give thrust within 1 % of each other; a one-blade rotor's mean equals a symmetric ring's per-blade mean.
5. Fuel and intake: a rotor engine at altitude where intake air is short throttles down; fuel use equals the configured rate times output.
6. Stock-craft invariant (no rotor, no change); the 6 stock crafts that use the nine blade parts keep their current wing-surface behaviour unless the blade sits on a rotor.
7. Save/resume mid-spin: the same `omega` and angle to 1e-9.

## Risks

- `rotorSpoolTime = 150` and `rotationMatch = 0.009` have no unit in the files; one named constant each, picked from observation 5.
- Averaged blade forces miss vibration, ground resonance and retreating-blade stall (the lift model has no blade-element effects beyond the curves); documented, not a goal.
- Blade tips supersonic at 460 rpm for large rotors: the Mach rules of the lift curves handle it; the plan checks the tip speed against `liftMachCurve` for the 9 blades at 460 rpm.
- Rotor mass and ring placement: 24 attach nodes can carry 24 blades: the cost is per blade, so per-step work is O(blades x K).
