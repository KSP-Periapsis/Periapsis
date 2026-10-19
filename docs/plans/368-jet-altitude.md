# 368-jet-altitude.md — The jets' readouts show the thrust and intake air the thin air gives them

**Status:** DONE (2026-10-19). Shared `sim/` only (the Godot head reads the same snapshots; Unity frozen, not touched). **Fixes:** the owner report "at 42 km both engines claim 130 kN and intake air reads 4".
**Branch:** `368-jet-altitude`
**Evidence:** `tests/Periapsis.Sim.Tests/JetAltitude368Tests.cs`, numbers below. Model values are `[C]` from the part cfgs and atmosphere data; the formulas that combine them stay `[H]` as plans 091 and 191 left them.

## Goal

Flying the stock `Aeris 4A` (two `turboFanEngine`, 130 kN rated each) at about 42 km, the owner saw both engines claim 130 kN and the intake air read 4, yet the vertical speed went from positive to negative. At that height the thrust must be about nothing, and every readout must say what the engines deliver, not what they are rated at.

## Diagnosis (measured, not assumed)

The **physics was already right**; the **readouts were wrong**. Measured with the shared sim, full throttle, 6 s after placing the plane (`Whiplash_thrust_intake_and_readouts_follow_the_air`, 30 rows):

| Altitude | Mach at 700 m/s | rho kg/m3 | atmCurve | thrust, 2 engines (700 m/s) | intake gathers (units/s) | engines draw |
|---|---|---|---|---|---|---|
| 5 km | 2.1 | 0.638 | 0.61 | 594 kN | 951 | 24.2 |
| 15 km | 2.3 | 0.110 | 0.34 | 514 kN | 168 | 21.0 |
| 20 km | 2.5 | 0.041 | 0.111 | 156 kN | 55 | 6.4 |
| 25 km | 2.3 | 0.0155 | 0.021 | 28 kN | 19.9 | 1.15 |
| 30 km | 2.3 | 0.0059 | 0.0033 | 4.3 kN | 7.5 | 0.18 |
| 35 km | 2.2 | 0.0024 | 0.0006 | 0.7 kN | 3.0 | 0.03 |
| 42 km | 2.1 | 0.00077 | 0.0001 | 0.1 kN | 1.0 | 0.00 |

(The rows are the 700 m/s start of the grid. The plane is read 6 s later, after it has gained speed on the thrust: 824 m/s at 5 km, 872 at 10 km, 845 at 15 km, 745 at 20 km, 709 at 25 km, about 700 above that. The Mach column is for 700 m/s and is only a guide.)

So: the `atmCurve` (density over 1.225) and `velCurve` (Mach) are applied; thrust at 42 km is 0.1 kN. The intake gathers `K·area·rho·(v + intakeSpeed)·machCurve` and falls in proportion to the density (42 km over 5 km: 1.0 over 951 units/s against a density ratio of 1/830). Engines and intakes behave as the owner expects. What the owner read was:

1. **Part window "Engine: 130 / 130 kN"** (`DemoFreePlaySession.BuildEngineInfo`): the spool branch set the current thrust to `maxThrust · output` and left out the jet factor, so a jet always read its rated thrust. **Fixed:** the factor is applied (`PartEngineInfo.JetScale`, `IsJet`); the window also has an "Air thrust: x % of rated" row.
2. **HUD thrust-to-weight** (`BuildFlightHudSnapshot`): rated thrust at the ambient pressure times the throttle, no jet factor and no spool. **Fixed:** a jet reads the last step's applied thrust.
3. **No flame-out indication in thin air.** The air-breathing engine read "[flamed out]" only when its propellant was gone. **Fixed `[H]`:** below `DemoFreePlaySession.JetFlameoutScale` = 1 % of rated thrust at a commanded throttle the window says flamed out (about 30 km at 450 to 700 m/s, 35 km on the grid).
4. **"Intake air 4"** is the buffer of the two intakes (2 units each, a part's own tank), full because the intakes gather far more than the engines draw: at every altitude on the profile the supply is 3 to 100 times the draw (the engines' draw falls with the same atmCurve), so the buffer never drains and no *air starvation* flame-out happens at these speeds. The `K = 120` scale is still `[H]` and calibrated only to hold full thrust standing on the runway (plan 091). **Added:** the intake part window row "Intake: gathering x units/s, engines draw y" (the gathering rate follows the density; the buffer does not).

The thrust ceiling is therefore the atmCurve, not the intake air. Not changed: K, the demand rule (draw follows thrust), the curves.

## Measured ceilings (stock `Aeris 4A`, 19.3 t, full throttle, `JetAltitude368Tests`)

- Thrust equals weight (thrust-to-weight 1) at about **19.7 km** (700 m/s start) (TWR 0.91 at 20 km and 745 m/s, 0.64 at 482 m/s).
- Thrust equals level-flight drag at about **36.6 km** (700 m/s start) (linear between 35 and 40 km; at 35 km thrust 0.7 kN against 0.6 kN drag).
- Thrust factor below 1 % (flame-out indication): 1.1 % at 29.9 km and 450 m/s, 1.7 % at 700 m/s, so the line is crossed at about **30 km**; 0.2 % at 35 km, 0.01 % at 42 km. At 42 km: 0.1 kN against 260 kN rated.
- The climb at capped speed (`Climb_at_capped_speed_levels_off_where_lift_runs_out`, 700 m/s, 10 degrees of climb): reaches **15.45 km** and levels off there on **13 %** throttle with the AoA at 4.7 degrees: the *wing* is the limit, not the engines. With the throttle uncapped the plane runs to Mach 3.7 and the airframe is lost (plan 191's known runaway), so the ceiling in the original has to be compared with the table, not the uncapped climb.

For the owner to compare with the original: at 42 km both engines should give almost nothing (here 0.1 kN), the thrust should pass the weight near 20 km, and the plane should be unable to stay level on engines alone above about 35 km.

## The aerospike check (coordinator follow-up)

At 42 km, 1,000 m/s, the same plane with the `toroidalAerospike` lit (180 kN, thrust 0.01 to 0.1 degrees off the nose), level and 10 degrees nose-up (`Rocket_at_42_km_vertical_acceleration_follows_the_forces`): the vertical acceleration the sim integrates equals the one the forces predict (thrust, drag, lift along the local up, minus `mu/r^2` = 8.57 m/s2, plus the centrifugal term `v_t^2/r` = 2.2 to 2.5 m/s2) to **0.0001 m/s2** over 10 s. Level: measured -6.3 m/s2 (the thrust is horizontal; net gravity is 6.3). At 10 degrees up: -4.5 m/s2 (thrust adds 180 kN x sin 10 / 19.3 t = 1.6 m/s2). So vertical speed keeps falling at 42 km with the nose 10 degrees up, and that is correct for this plane: the aerospike's thrust is below the weight (TWR 0.95) and there is almost no lift. The mass falls from 19,304 kg to 18,872 kg over the 10 s burn and is read each step.

## Tests

`tests/Periapsis.Sim.Tests/JetAltitude368Tests.cs` (install-backed, return early without one):
- `Whiplash_thrust_intake_and_readouts_follow_the_air`: the 30-row table; engine rows, part window and HUD thrust-to-weight equal the applied thrust (3 %, 10 %), 42 km under 1 kN and flamed out, 5 km not, intake supply follows the density ratio, the thrust fades by over 100x from 5 to 35 km, the thrust-equals-drag and thrust-equals-weight altitudes.
- `Climb_at_capped_speed_levels_off_where_lift_runs_out`.
- `Rocket_at_42_km_vertical_acceleration_follows_the_forces` (AoA 0 and 10).

## Risk

| Concern | Impact | Mitigation |
|---|---|---|
| Flame-out threshold 1 % is a choice | Low | `[H]`, named constant; window label only, thrust unchanged |
| K (intake scale) never measured | Medium | Unchanged; the reference reading of intake air in flight is the next observation to ask the owner for |
