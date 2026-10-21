# 470-valthopter-hover.md - The stock helicopter's own saved blade values: it holds a hover

**Status:** DONE (2026-10-21). Shared `sim/` and `data/` rules (Unity frozen, ADR-017) and a Godot harness trace. **Branch:** `470-valthopter-hover`. Follow-up to plans 465 and 467, which disagreed about the stock `Val-Thopter` and left it tipping over. **Fixes:** the "Stock `Val-Thopter` pitches up and tumbles after lift-off" entry of `known-bugs.md`.

## Goal

The Val-Thopter takes off and hovers with the controls the original uses (its description: "Custom 1 to activate engines, Main throttle to control lift/blade pitch"), from the values its own craft file saves, with no craft-specific rule.

## Problem

### The two runs agree; they measured different things

`-harness launch -site runway` flies full throttle with the stage pressed at 1 s and reports the altitude **at 30 s**. Plan 465 quoted a climb ("78 m in 5 s") from a thrust test; plan 467 quoted the harness's last reading. A per-half-second trace (new, `launchTrace` in the harness JSON) shows what the last reading is: the rotors spool at 150 rpm/s (460 rpm at 3.1 s), the craft leaves the runway at 3.5 s, pitches over in 1.5 s (HUD pitch 82, 56, 11, -47 degrees), peaks at 11.3 m at 8 s and hits the ground at 9.5 s (38 parts become 2). The 30 s altitude (0.85 m on `origin/main`, 1.2 m on plan 467's branch) is the wreck. Neither the KAL's head start (the play head is set on the first step) nor the throttle differs between the runs: the 78 m is not reproduced by any harness run or test (the stock craft, thrust 1.44 of its weight at throttle 1 as plan 465 measured, leaves the ground and tips over in every one).

### What the craft file says that the build did not read (`[C]`, `Val-Thopter.craft`)

| Saved on | Value | Read before |
|---|---|---|
| the 4 blades of the two rear rotors | `precessionControl = True` | no (kept, not modelled) |
| the 2 blades of the second rear rotor (it turns the other way) | `deployInvert = True` | no |
| all 12 blades | `ignorePitch`, `ignoreYaw`, `ignoreRoll = False` (the part config says `true`: a fan's blades) | no: the flags came from the part config only |
| 10 blades (the side rotors' 8 and the first rear rotor's 2) | `authorityLimiter = 3` (the part config 5) | no |
| the 2 blades of the second rear rotor | `authorityLimiter = 0` (with `deployInvert`: they only cancel the first rear rotor's collective lift, they do not steer) | no |
| the KAL | one deploy-angle track per rotor (4 tracks, all 0 to 20 degrees over one of five seconds, 1 or 3 `SYMPARTS` each) | yes, each rotor gets its own pitch (checked: 0.33 on all four) |
| the four rotors | `rpmLimit = 460`, `servoMotorLimit = 100`, `servoMotorIsEngaged = True` (one per rotor, counter-rotating pairs) | yes |

Rotor rpm, blade counts and deploy angles per rotor were not mis-read. The pitch imbalance was real and had two causes in the saved values:

1. **`deployInvert`.** With the second rear rotor pitched the same way as the first, the rear pair gave 3.9 kN at z = -0.57 m and the side pair 8.1 kN at z = +0.03 m about a centre of mass at z = -0.016 m: -1850 N m on roughly 200 kg m^2, which no hold carries. With `deployInvert` the rear rotors push against each other (net a few percent of a side rotor's thrust at rest) and the lift is the side pair, whose thrust centre is 4 cm from the centre of mass: the craft is balanced by design (`[H]` for the meaning of the flag: the install's other `deployInvert = True` blades are the Rotodyne's 12 propeller blades, all of them, which push the same way round on both its rotors).
2. **No steering.** The 12 blades are meant to be the helicopter's cyclic and the build gave them none, so the hold had only the reaction wheels.

### Two bugs in plan 463's steering that the stock helicopter is the first craft to meet

- The steering authority told to the control law was measured at **zero collective pitch** (`RotorBladeAero.Response`), where a blade's lift slope is the steepest. At the collective a hover needs, or at 20 degrees, past the peak of the lift curve, the blades gave 20 to 50 % of it (probe: pitch authority told 1847 N m, achieved +407 and -914). The control law credited the blades with torque they did not make and left the reaction wheels idle.
- `FlightSession.Step` called `ControlSurfaces.Reset()` when the vessel had no wing surface, which also zeroes the assist trim. A helicopter has none, so the trim integral (plan 355: 0.5 s) never grew past one frame's worth (12 to 20 N m against the 380 N m the thrust moment needs) and the hold sat at a steady offset, 30 degrees at the first hover that worked.

## Solution

- `BladeControl` (`sim/Robotics/BladeControl.cs`): what a craft saves on a rotor blade's `ModuleControlSurface` that differs from the part config (the three ignore flags, `authorityLimiter`, `deployInvert`), kept per blade in the servo states the way plan 467 keeps a blade's axis binding (`Extra` text, so it survives a flight save), and read by `RotorBladeSet.ControlOf`.
- `RotorBladeAero`: a blade's steering is allowed by the saved flags over the config's; its steering deflection is limited to `ctrlSurfaceRange * authorityLimiter / 100` (`SteerRangeRadians`: the install's blades all come to about 3 degrees, 60 * 5 %, 15 * 20 %, here 60 * 3 % = 1.8 `[H]`); a blade saved with `deployInvert` pitches the other way; the response that decides the signs and the authority is measured about the blade's collective pitch.
- `FlightSession`: a vessel that steers with rotor blades keeps its assist trim when it has no wing surface.
- Harness: `launchTrace` (half-second altitude, vertical speed, attitude, turn rate) in `harness-launch.json`, and `PERIAPSIS_LAUNCH_THROTTLE` for the launch scenario.
- `DemoFreePlaySession.RotorSteeringProbe`: the blades' force and torque and the authority told to the control law for a given steering command (a test and harness diagnostic).

## File changes

| File | Change |
|---|---|
| `data/Parts/LiftingSurfaceData.cs` | `AuthorityLimiter` of a control surface |
| `sim/Robotics/BladeControl.cs` | New |
| `sim/Aero/RotorAero.cs` | Saved flags, authority, `deployInvert`, response about the collective |
| `sim/Aero/ControlSurfaces.cs`, `sim/Physics/FlightSession.cs` | The trim survives a vessel with no wing surface that steers with rotors |
| `sim/Presentation/DemoFreePlaySession.Servos.cs`, `.Rotors.cs` | Blade records at spawn; the rotor set carries them; `RotorSteeringProbe` |
| `godot/Scripts/Harness.cs` | `launchTrace`, `PERIAPSIS_LAUNCH_THROTTLE` |
| `tests/Periapsis.Sim.Tests/Helicopter470Tests.cs` | New |
| `docs/39-robotic-parts.md`, `docs/plans/known-bugs.md` | What is read; what is still open |

## Outcome

- **The two runs:** plan 465's commit and `origin/main` give the same trace in `-harness launch -site runway` (identical to four digits: peak 11.34 m at 8 s, 0.8535 m at 30 s). The "78 m" is not reproduced.
- **Hover (test, 1 km, rotors spun up, assist on, throttle 0.02, 12 s):** worst tilt 8.1 degrees, altitude change -3.8 m, pitch trim 380 N m (before: the craft tipped past 100 degrees within 5 s at every throttle). Rear rotors at rest: +2802 and -2838 N, side rotors 5550 N each.
- **Hover (harness, runway, `PERIAPSIS_LAUNCH_THROTTLE=0.035`, 30 s, assist on):** off the runway at 3.3 s, 4 to 7 m up for 18 s with the attitude within about 15 degrees, then a touchdown with thrust on tips it over (21 s). At full throttle it does not lift (thrust 0.97 of the weight: the blades are past the lift peak at 20 degrees), listed in `known-bugs.md` with the crew mass that is not simulated (`kerbalCrewMass`) and the phugoid.
- The steering authority told to the control law now equals what the blades give (probe: 665 N m told, 665 achieved on pitch; 1977 against 1980 on yaw). The editor keeps a blade's saved values through load and save (`BladeControl.SettingsFromModule` and `ModuleOf`).
- Not done: `precessionControl`; crew mass; a pilot's throttle in the harness.
