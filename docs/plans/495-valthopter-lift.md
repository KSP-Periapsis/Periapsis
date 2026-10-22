# 495-valthopter-lift.md - The stock helicopter's blade lift: what was checked, what is still a guess

**Status:** DONE (2026-10-22). Investigation; no change to `sim/` rules. **Branch:** `495-valthopter-lift`. Follow-up to plan 470's open entry "Stock `Val-Thopter` hovers, but not as the original does yet". **Fixes:** nothing of that entry is closed; its first and second bullets are rewritten with the measurements (`known-bugs.md`).

## Goal

Find out whether full throttle gives only 0.97 of the weight because the blade's lift curve or its angle of attack is read wrong.

## Problem

Plan 470: the blades' lift peaks near 6 degrees of pitch and the saved KAL ends at 20 degrees, past it.

## Investigation (measured, `Helicopter495Tests`, `[C]` for what the build does)

- **Curve and argument.** The fan blade (`smallFanBlade`) names `liftingSurfaceCurve = Custom` with its own keys (0 to 1 at a sine of 0.08, 0.5 at 0.3, 0 at 1). The argument is the sine of the angle of attack: the install's default wing set has keys at 0.2588, 0.5 and 0.7071, the sines of 15, 30 and 45 degrees, and plan 170's `deltaWing` reading (88.1 against 87.5 kN) already depends on it. Reading it as radians instead moves the 20 degree value by under 2 percent.
- **Angle of attack.** A blade turning in its rotor's plane at 284 m/s meets the air in that plane; the collective pitch is added to the angle (`SampleLiftingSurface`), so a probe prints an angle of attack of the pitch. No wrong axis.
- **Speed and Mach.** The displaced point (`velocityOffset` -5.8 m, outward) gives 284 m/s at 1 km and a local Mach of **0.85**; the 0.23 plan 458 wrote in `docs/39` was wrong (corrected there). The fan's `liftMachCurve` is 0.27 at Mach 0.3 and 0.2 at 0.7: flat over the range a blade sees, so thrust hardly depends on the exact Mach.
- **Rotor speed.** The rotors hold the saved 460 rpm at every throttle (motor torque is not the limit).
- **Thrust against throttle** (1 km, rotors at 460 rpm, weight 8.28 kN): 0.02 gives 8.5 kN, 0.05 gives 15.1 kN (1.82 of the weight, the peak), 0.10 gives 13.1 kN, 0.20 and beyond give 6.5 to 6.6 kN (0.79). The play head is the throttle times the program's 5 s and the pitch track ends at 1 s, so the pitch is at 20 degrees from a throttle of 0.2 up.
- **Fixed throttle, assist on (sim, 30 s from hover at 1 km):** throttle 0.03 climbs 19 m in 10 s, then sinks as the tilt grows 12 to 19 degrees; the assist trim reaches 1300 N m (380 N m at rest) before it is lost at 20 s. Throttle 0.17 and 1.0 sink from the start. The tilt grows steadily in all three: no rotor flapping, no pilot.

## Outcome

No bug in the blade's lift curve or its angle of attack. The saved values cannot give a climb at full throttle with the install's curve (20 degrees is 0.43 of the peak); the three remaining readings that could (the vessel's Mach for the blade, the throttle's span over the track instead of the program, a deploy angle that is not the pitch in degrees) are `[H]` and written in `known-bugs.md` with what an owner reading would settle. Thrust at full throttle: 0.79 of the weight at 1 km (0.97 on the runway); it does not climb at full throttle, and it hovers and climbs only at a throttle of a few percent. `Helicopter495Tests` pins the thrust curve (peak above 1.5 of the weight at throttle 0.05, full throttle between 0.6 and 1.0).
