# Plan 2093: the moho lander breaks when leaned over by key taps during the ascent

**Status:** done. Fix A (the stress frame, `bb1d0537`) and fix B (no wind-up in the actuator lag, the lag's state held inside the craft's capacity, `f740adac`)
are in, and the owner confirmed both in the game (2026-11-28): with A the craft "did not break and i was able to go up to about 45 degrees on ascent and next
stage"; with B, "Flight feels good". The hold's swing from stop to stop is gone and a short tap keeps its push (six 0.2 s taps turn the owner's craft 2.8
degrees, settled 1.7 s after the last). C is not needed: the owner, 2026-11-28, "controls feel good now, i can easily get moho lander to orbit with FAR
on". Its experiment switches (below) are left off and can go in a later clean-up. Continues plans 2083 and 2088.

## Problem (owner, 2026-11-28)

The "moho lander" craft (save `test3`, every mod on, native mod host, hosted aerodynamics), during the ascent with the apoapsis near 30 km: tapping the yaw key
to lean over starts a wobble that grows until the craft breaks apart. Since plans 2083 and 2088 it breaks later in the ascent, but it still breaks. The owner's
impression: the air does not break it, the wobble does. Key taps are how a keyboard player steers gently (owner requirement): a burst of taps must be the gentle
path, never the one that breaks a craft or excites an oscillation.

## What was measured

Craft: the save's `Editor/launch.craft` as of 2026-11-28 09:36:13 (78 parts, 15 struts, unchanged for the whole investigation), copied to a run folder. Root
part: the probe core at the top. First stage: one `Size2LFB_v2`, two `Pollux`, two clamps. Install: a temporary copy of the modded install.

Harness: `-harness launch`, one 30 Hz tick a frame, full throttle, stage at 1 s, stability assist on unless said, new `PERIAPSIS_LAUNCH_TAPS=<start>,<tap>,<gap>,
<count>,<rate>,<axis>` (yaw taps of the key's own rate, 0.785 rad/s), report `tapTrace` (one line a tick: rates, hold error, wheel and gimbal torque, nozzle
angle, aerodynamic moment, the worst joint, and the named joint's load split by what loads it). "Reduced set" is `ModuleManager.4.2.3.dll, ModularFlightIntegrator,
FerramAerospaceResearch, KSPCommunityFixes, ReStock, ReStockPlus` (the mods that change this craft's flight); "all mods" is the README's standard list (60 entries).

The ascent flown straight up: 45 s is 8.2 km, 431 m/s, 37 kPa, apoapsis 18 km; 55 s is 13.2 km, 590 m/s, 26.6 kPa, apoapsis 31.7 km; 60 s is 16.3 km, 684 m/s,
19.5 kPa, apoapsis 41.8 km. The first stage burns out near 71 s.

| Run | Mods and aerodynamics | Input | Peak joint | Result |
|---|---|---|---|---|
| h1 | all mods, hosted aerodynamics | 6 taps of 0.2 s, 0.5 s apart, from 45 s | 97.8 % `fuelTank_long` | no break (2 % short) |
| h2 | all mods, hosted aerodynamics **off** | same | 104 % `fuelTank_long` | **breaks** at 48.5 s, apoapsis 20.6 km, 31.1 kPa |
| r3 | reduced set, hosted aerodynamics | 6 taps of 0.2 s from 55 s | 110 % `fuelTank_long` | **breaks** at 58.4 s: 15.3 km, 651 m/s, 21.7 kPa, apoapsis 38.3 km |
| k1 | reduced set, hosted aerodynamics **off** | same | 105 % | **breaks** (21.4 kPa) |
| k5 | `ReStock`, `ReStockPlus` only, native host off | same | 77.7 % | no break; the hold swings stop to stop for the rest of the run |
| k2 | reduced set, **stability assist off** | same | 73.4 % | no break, no oscillation, the craft turns 17.8 degrees |
| k3 | reduced set, assist on, **no taps** | none | 45.3 % `Decoupler_2` | the steady thrust load |
| k4 | reduced set, the bench craft (70 parts, no struts) | same taps | 99.6 % `MK1Fuselage` | no break (0.5 % short) |
| s1 | reduced set | **one** 0.1 s tap at 60 s | 45.9 % (the tank joint 44.6 %) | no break |
| s3 | reduced set | **one** 0.3 s press at 60 s | 107 % `fuelTank_long` | **breaks** 0.3 s after the press: 16.6 km, 691 m/s, 18.9 kPa, apoapsis 42.7 km |

In-process probe (`SteerTapProbeTests`, the install's part configs with no patches applied, our aerodynamics, so the boosters have no gimbal and nothing has a
response speed): the same six taps at 45 s peak at 48 % (`Decoupler_2`, the thrust load), the nozzle on its 1.5 degree stop at every release.

The smallest input that breaks it is **one yaw press of 0.3 s at 60 s** (s3). No tap train is needed.

### The failing joint

`fuelTank_long` (FL-T800) on `advSasModule`: the 1.25 m stack joint of the upper section, the one the owner named in plan 2083. No strut crosses it: the four
struts on `advSasModule` go up to the tank above, the three on `fuelTank_long` go down to the adapter below. So the owner's struts neither fail nor carry this
joint; a strut across it would divide its load (`1 / (1 + struts)`) and hide the fault.

The joint's load at the break (r3, 58.433 s), by what loads it:

| Part of the load | Ratio |
|---|---|
| Everything | 1.103 |
| Without the angular acceleration | 0.004 |
| Thrust alone | 0.004 |
| Aerodynamics alone | 0.000 |
| Angular acceleration alone | 1.103 |

The whole load is the craft's angular acceleration: the ratio is 4.2 times alpha (rad/s^2) on every tick of every run (0.2352 gives 0.996, 0.2623 gives 1.103),
and alpha follows the nozzle angle (4.5 degrees, the stop, gives 0.23 to 0.26 rad/s^2 at 55 to 60 s). The joint is over its limit whenever the nozzles sit on
their stops for three ticks, and from about 50 s on (the moment of inertia falls from 28 to 17 million kg m^2 as the tanks drain) the stops alone are enough.

### The oscillation

- Period 1.3 to 1.6 s: the nozzle runs stop to stop (plus and minus 4.5 degrees) as a triangle wave at 15 degrees per second (0.5 degrees a tick), 0.6 s
  each way. Yaw rate up to 0.14 rad/s, hold error up to 6.3 degrees after six taps (r3g, the craft kept whole by the experiment below).
- It is forced by the taps and then **self-sustained**: after the last tap (59.2 s) the hold alone keeps the nozzle going stop to stop with no input, rate plus
  and minus 0.075 rad/s, hold error 1.2 degrees, not decaying over the 6 s recorded (peaks 1.25, 1.18, 1.27, 1.23 degrees). At 45 s (more inertia) it settles
  in one swing. Without the mod's gimbal patch (k5, the nozzle answers at once) it also swings stop to stop after the taps.
- Torque split at the stops: gimbal 3.3 MN m, wheels 21.9 kN m (0.7 %), no RCS, no surfaces. The hosted aerodynamic yaw moment is 0.06 to 0.78 MN m and grows
  with the lean (the craft is aerodynamically unstable, blunt top), but the break also happens with the hosted aerodynamics off (h2, k1). In pitch the nozzle
  holds 1.25 degrees against a steady hosted aerodynamic moment of 1.29 MN m.
- One 0.1 s tap (s1): nozzle to +1.15 degrees, then -1.85 (the stop after the release is larger than the tap), then +0.7; the attitude ends within about
  0.05 degrees of where it started. The tap is undone.

## Cause

Three things, in order of what they explain.

1. **The stress pass charges the nozzles' own turning of the craft to the joints as a load nothing causes (the break).** `StartStressPass` puts each engine's
   thrust on its part along `ThrustAxisBody`, the undeflected axis. The gimbal's sideways force is not in the frame, nor the reaction wheels' torque, nor (under a
   hosted aerodynamics mod) any aerodynamic force (the "aerodynamics alone" row is zero with the mod on). The angular acceleration, though, is taken from the
   craft's real change of rate, which those loads produced. The solver then finds a craft that accelerates in rotation with no moment on it, and the missing
   moment (the whole craft's inertia times alpha, 4.6 MN m at the break) lands on every joint between the root and the engines. This craft's root is the probe
   core at the top, so that is the whole stack, and the thinnest joint on it fails. Plan 2083's Cause said the deflection enters as an external force; the code
   does not do that.
   Check (an experiment switch, since replaced by fix A: the gimbal torque of the step added as a sideways force at the engines): the same run (r3g) peaks at
   46.6 % (`Decoupler_2`, the thrust load) and does not break; the tank joint peaks at 31 % with the nozzles on their stops for 88 ticks. In the probe (our
   aerodynamics, a wide slewed gimbal) the same switch takes `Decoupler_0` from 128 % (break) to 30 % and the tank joint from 96 % to 25 %.
   The same phantom load is what the head draws as a bend from 65 % up, so part of the wobble the owner sees is drawn flex of a load that is not there.
2. **The actuator lag winds up (the self-sustained swing).** The control law's demand is not limited to what the craft can make (a full key press asks for
   63 MN m of a 3.3 MN m craft; the hold's rate term asks for `I * 11.2 * omega`), and plan 2083's lag follows that demand, not the torque made. When the demand
   reverses, the lag state has to fall from many times the capacity before the actuators leave their stop: `0.15 s * ln(ratio)`, up to 0.4 s of full torque the
   wrong way. Plan 2088's predictor clamps its own prediction but not the lag, so it does not see this.
   Check (`PERIAPSIS_X_LAG_CLAMP=1`, the lag state held inside the capacity, on top of the stress switch, e1): after the taps the rate is 0.00005 rad/s and the
   nozzle 0.06 degrees (against 0.085 rad/s and the 4.5 degree stop); peak rate 0.058 (against 0.141), 2 ticks at the stop (against 88).
3. **The hosted aerodynamics mod's config patch and how we read it (why it is worse with every mod on).** `FerramAerospaceResearch/stockEngineGimbalIncrease.cfg`
   multiplies every `gimbalRange` by 1.5 and sets `useGimbalResponseSpeed = true`, `gimbalResponseSpeed = 15` on every gimbal. `ReStockPlus` gives the boosters
   a 3 degree gimbal, so they swing 4.5 degrees and the craft has 3.3 MN m of gimbal torque (1.6 MN m from the centre engine alone in the unpatched probe).
   Plan 2083 reads the 15 as degrees per second, a hard rate limit: stop to stop takes 0.6 s, a rate limit inside a saturated loop. Its units were an assumption.
   Check (`PERIAPSIS_X_GIMBAL_EXP=1`, the 15 read as a first-order rate, a time constant of 1/15 s, e2): the swing after the taps is gone as well (rate
   0.00004 rad/s), 11 ticks at the stop.

Also measured, smaller:

- **Every release hands back to the hold with a kick.** The hold's target is seated at the tick the key is released (`MaintainHoldAttitude` reads the raw key),
  while the craft still turns; the release ramp falls at 0.3 rad/s^2, which is more than this craft can do (0.19 to 0.26 rad/s^2), so the rate loop puts the
  nozzle on the opposite stop, and the hold then pulls the craft back to where the key was released. That is why a 0.1 s tap is undone and why six taps with the
  assist on turn the craft 5 degrees against 17.8 with it off. Seating the hold when the release ramp ends (`PERIAPSIS_X_HOLD_SEAT=1`) changes nothing on its own
  (e3: still stop to stop) and helps with the other two (e4, all three: no tick at a stop, hold error at most 0.30 degrees, settled 0.4 s after the last tap).
- The slew step is `rate / widest cone` for every nozzle, so an engine with a narrower cone moves slower than its own response speed.

Not the cause: the air (h2 and k1 break with the hosted aerodynamics off; the aerodynamic share of the failing joint's load is zero), the struts, the tap period
(one press breaks it).

## Change (A, implemented: the stress frame is consistent with what moves the craft)

**The loads go on the parts that make them** (`DemoFreePlaySession.Stress.cs`, `StartStressPass`):
- **Deflected nozzles** (`AddGimbalLoads`): the step's gimbal torque (after the slew) is shared between the gimbal mounts as the control law shares it (thrust
  share, arm, cone, per axis), and each mount's share is the sideways force at its engine that makes that moment about the centre of mass
  (`F = (tau x axis) / (arm . axis)`). `GimbalMount` carries its part's index for this (`PartIndex`, filled by `BuildGimbalMounts`).
- **Reaction wheels** (`AddWheelLoads`): the step's wheel torque as a moment on the wheel parts, shared by their torque (the list is made when the topology is).
- **RCS** (`AddRcsLoads`): every nozzle that fired, for torque or translation, as its thrust at its own place on its part; with the old whole-part thruster model
  (no direction) the step's RCS torque goes on the thruster parts as a moment.
- **Hosted aerodynamics** (`AddHostedAeroLoads`): under a hosted aerodynamics mod our sampler fills nothing, so the mod's own load on each part goes in. The
  session names the controlled vessel's parts to the provider for the step (`ExternalModules.AeroPartBuffer`, an `ExternalAeroPartBuffer` the session owns; the
  id array is made when the part list changes); the native host writes each part's force and moment into the arrays as it sums the vessel's total
  (`NativeModuleProvider.CollectAeroForces`, a part-to-index map rebuilt when the id array or the flight's part count changes). The pass maps them as the
  vessel's total is mapped and scales them to the tick's dynamic pressure. The static is set only around the provider's step.
- Thrust along the axis and our own per-part aerodynamics are as before.

**The rotation the joints are charged for is the frame's own** (`JointStressSolver.AlphaOf`, `StressFrame.DeriveAlpha`, set by the flight). Of the two ways
to make the frame consistent (keep the measured change of rate and show nothing is left at the root, or derive the acceleration from the frame), the derived
one is the exact one: `I alpha = tau - omega x (I omega)` about the frame's own centre of mass, with the frame's own masses, leaves exactly nothing at the root
whatever is in the frame. The measured rate cannot do that: the physics turns the craft with one scalar inertia (14 % above the frame's point masses on the
stock rocket: measured 1.61 rad/s^2 against 1.86 from the frame), it holds loads the frame does not have (a hosted mod's body load, the axial loss of a
deflected nozzle), and it is a difference of two rates over a tick. Each of those was a moment on the root path. It costs one more pass over the parts on the
worker and removes the session's previous-rate state; nothing is allocated per tick. Each part gets its own inertia (`OwnGyrationRadiusSquared`, 0.25 m^2 [H]) in
the derived acceleration and in the load alike, so a roll torque on a straight stack (no inertia as points) has an answer. A hand-made frame that states its own
acceleration (`DeriveAlpha` false, the default) is solved exactly as before, to the bit.

`StressResult` now reports the acceleration charged and what is left at the roots (`Alpha`, `RootForce`, `RootMoment`).

Not in the frame, so not charged (and no longer charged by accident): a hosted mod's body load (plan 1794, a DLL engine's thrust: only the vessel total is known),
and under a hosted aerodynamics mod the sim's own sample of an open canopy (the mod's share of that part is used instead).

Removed: the experiment switch `PERIAPSIS_X_STRESS_GIMBAL`, and `_NO_LAG`, `_NO_SLEW` (never used in a measurement).

## Outcome

Harness, the owner's `launch.craft` (the 2026-11-28 09:36:13 version), same inputs as the table above:

| Run | Before | After A |
|---|---|---|
| s3: one 0.3 s yaw press at 60 s, reduced set | 107 % `fuelTank_long`, **breaks** | peak 48.4 % `Decoupler_2`, no break; the tank joint 1.1 % |
| r3: six 0.2 s taps from 55 s, reduced set | 110 % `fuelTank_long`, **breaks** | peak 47.7 % `Decoupler_2`, no break; the tank joint 1.3 % |
| h1: six 0.2 s taps from 45 s, all mods | 97.8 % `fuelTank_long` | peak 42.1 % `Decoupler_2`, no break; the tank joint 1.6 % |
| Stock rocket (`Kerbal X.craft`, no mods), a 0.5 s pitch press at 20 s (`PERIAPSIS_LAUNCH_STEER=20,0.5,0.785`) | 28.5 % `Decoupler_2` | 11.2 % `liquidEngine1-2` (the thrust load) |

- The moment left at the root is zero on every tick of the three runs (`rootMomentLeft` in the tap trace).
- The tank joint's 1 to 2 % is what the small section above it needs (thrust and control 0.9 %, hosted aerodynamics 0.4 to 1.0 %). The hosted aerodynamics now
  reach the joints (the share was 0.000 before).
- 45 % at `Decoupler_2` is the craft's steady thrust load (k3, no taps); the taps add 3 points.
- **The oscillation is as it was**: 88 ticks with the nozzles on their stops in r3, yaw rate up to 0.14 rad/s, the hold swinging stop to stop after the taps.
  A only stops it from breaking the craft. B and C are for that.

## Test changes

Fast, no install (`JointStressSolverTests`):
- `A_frame_that_derives_its_rotation_leaves_nothing_at_the_root`: a stack rooted at its top with a deflected nozzle, a wheel moment, an RCS jet and a spin leaves
  under 1e-6 N and 1e-5 N m at the root; the same loads with the rotation stated as zero leave over 1e5 N m.
- `A_gimbal_turn_loads_a_joint_with_what_is_above_it_not_with_the_whole_craft`: the joint under the core carries the core's mass at the core's acceleration (to
  1e-6), under 2 % of the craft's inertia times alpha; the pre-2093 frame (the rotation charged, the side force left out) puts over half of it there.
- `A_roll_torque_on_a_straight_stack_has_an_answer`.
- The ten older solver tests pass unchanged (they state their own acceleration).

`AeroStressFlightTests` (install tier), one expectation moved:
- `A_stock_rocket_turned_sideways_at_high_dynamic_pressure_loses_parts` (70 degrees off the path at 450 m/s, 4 km, 74 kPa, expected a break) is replaced.
  It placed the craft again before every tick, so the measured change of rate was about zero and the old pass charged the whole aerodynamic moment as if the
  craft were clamped at its root: 146 %, four breaks. Nothing holds a rocket at 70 degrees: the air turns it. Left to fly from the same start the old pass gave
  79 % and no break (the part above 39 % being the inertia mismatch named above); the consistent frame gives 39 %, placed every tick or not. New tests:
  - `A_stock_rocket_turned_sideways_at_74_kPa_is_turned_by_the_air_and_keeps_its_parts` (held and free): no break, peak between 30 and 48 % (39 %).
  - `A_stock_rocket_broadside_at_very_high_dynamic_pressure_loses_parts` (held and free): 90 degrees at 1,000 m/s, 4 km, about 365 kPa: the winglets go
    (113 %). At 900 m/s (295 kPa) the peak is 96 %.
  - `The_pass_of_a_flight_leaves_nothing_at_the_root`: under 1e-3 N m on two flown cases.
- Unchanged: the four loosely flown rocket cases (12 %, 12 %, 12 %, and 11 % where it was 18 %), the plane cases (4, 21, 29 %; tears at 122 % and 221 %, were
  120 % and 219 %), the off switch, the threaded pass.

**Plan 1618's rocket tuning: owner decision, no retune.** `StressScale = 24` was set so that "only clearly abusive flying breaks" a stock craft, with the old
frame. A rocket's aerodynamic bending in the old frame held the root-path load that is now gone, so the stock rocket flown sideways now breaks at a little over
300 kPa broadside (the test's case is about 365 kPa), where in real flight it broke near 130 kPa (free, 90 degrees at 600 m/s: 107 % before, 55 % now). Planes
are unchanged (a wing's load is its own lift against its own mass). The owner (2026-11-28): "this is a game, not a simulator. It should be fun to play and should
allow for some errors during ascent". Nothing is retuned; the rocket broadside breaking at about 365 kPa stays.

**Owner's test of A (2026-11-28):** "it did not break and i was able to go up to about 45 degrees on ascent and next stage". What is left: "input at 10k, 470m/s
keeps it oscillating" (the hold's swing, fix B).

Plans 2083 and 2088: `ControlHandover2083Tests`, `Pivot2088Tests`, `GimbalEndToEndTests` pass unchanged (they do not assert a joint load). Their plan docs'
joint peaks (96 %, 79 %, 61 % on the moho craft; 29 to 38 % on the stock rocket) were this load.

Verification:
- `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors each.
- Quick tier: three `Passed!` lines (ModHost.Native 567 passed, 8 skipped; Data 1,388; Sim 6,247 passed, 1 skipped), 0 failed.
- Targeted, install tier included (`Stress`, `Flight`, `Attitude`, `Gimbal`, `Sas`, `Stability`, `Rover`, `Plane`, `Jet`, `Pivot`, `ControlHandover`, `Breakage`,
  `LegLanding`, `Hold`, `Chute`, `Launch` by class name): 1,440 passed, 5 skipped, 7 failed. The same seven fail on the untouched branch point (`0a8179df`):
  `PlaneHandling355Tests` (sideslip, elevator pulse), `JetAltitude368Tests` (capped climb), four `ScanCoverageFlightTests`.
- Not covered by a test: the native host's per-part write (`CollectAeroForces`); it is seen in the harness (the aerodynamic share of the tank joint is no
  longer zero under the mod, and nothing is left at the root).

## Change (B: no wind-up in the actuator lag)

Owner, 2026-11-28: "Continue with B", then, given the two forms below, "do one of them and let me test": **the state clamp is the one in.**
`FlightControls.ControlTorque`: the raw torque demand drives `ControlHandover`'s first-order lag, and the lag's state is then held inside what the craft can make
on each axis (the wheels, the gimbal at this throttle, RCS when on, the surfaces' authority; `ControlHandover.ClampLag`). The lag itself is unchanged (0.15 s,
the owner's choice of plan 2083). Its state never passes the capacity, so the actuators leave their stop the tick the demand reverses; before, the state followed
the raw demand (63 MN m asked of a 3.3 MN m craft) and had to fall back through the capacity first. A saturated demand reaches the stop within a tick or two,
so a short key tap keeps its push. The first form tried (the demand limited before the lag, "B" in the tables below) also ended the swing but shrank the taps;
it is not in the code. Both experiment switches (`PERIAPSIS_X_LAG_CLAMP`, `PERIAPSIS_X_LAG_STATE_CLAMP`) are removed.

Plan 2088's predictor (`omegaNow = omega + tau * Delivered / I`) reads the same state. It already clamped what it read to the wheels', gimbal's and RCS's
capacity; for a craft without surfaces that clamp now changes nothing (the state is inside it), so the prediction is the rate the torque on its way gives.
With surfaces the lag's input may hold their share too, which the prediction still leaves out (the surfaces' torque comes out of the deflected lift, not out of
this method): as before.


## Outcome (B)

The owner's `launch.craft` (the file of 2026-11-28 11:33:09, same size and part count as the 09:36 one, and the "before" run repeats the earlier numbers to four
digits), reduced mod set, hosted aerodynamics, assist on, harness as above. "Before" is fix A's code (the limit switched off in the same build for the
measurement; that switch is removed). Six yaw taps of 0.2 s, 0.5 s apart; the settle time is from the last release to the last tick with more than 0.005 rad/s.

| Input | Build | Ticks with the nozzles on the stop | Peak yaw rate, rad/s | Largest hold error, deg | After the last release | Yaw turned, deg | Peak joint |
|---|---|---|---|---|---|---|---|
| Six taps from 55 s (12.7 km, 573 m/s, 28 kPa) | before | 119 | 0.141 | 6.30 | **not settled in 9.5 s**: stop to stop, hold error 1.7 deg | -3.9 | 49.8 % |
| | B | 0 | 0.036 | 0.78 | settled in 1.8 s, 3 rate reversals | **-0.27** | 47.1 % |
| | state clamp (switch) | 2 | 0.058 | 1.50 | settled in 1.7 s, 4 reversals | -2.8 | 47.1 % |
| Six taps from 48 s (9.6 km, 474 m/s, 36 kPa: where the owner saw it) | before | 14 | 0.114 | 3.21 | settled in 0.7 s, 2 reversals | -9.1 | 43.0 % |
| | B | 0 | 0.020 | 0.37 | settled in 0.3 s, 1 reversal | **-0.46** | 43.0 % |
| One 0.3 s press at 60 s (16.3 km, 684 m/s, 19.5 kPa) | before | 99 | 0.117 | 3.86 | **not settled in 9 s**: stop to stop, hold error 1.7 deg | (swinging) | 50.1 % |
| | B | 0 | 0.057 | 1.48 | settled in 2.0 s, 5 reversals | -0.16 | 47.7 % |
| | state clamp (switch) | 5 | 0.061 | 1.64 | settled in 2.3 s, 5 reversals | -0.16 | 47.7 % |

- **The self-sustained swing is gone** in both forms: nothing sits on a stop, and what is left after a press dies out in about 2 s (a decaying ring of 3 to 5
  rate reversals on this craft, whose nozzles slew at 15 degrees a second: C's third item).
- At 48 s this tap train did not start the endless swing before B either (it settled in 0.7 s); the single press at 60 s and the taps at 55 s did. The owner's
  input at 10 km was not this exact train.
- **Taps with B are weak on this craft.** A 0.2 s tap ends with the lag at 74 % and the nozzle at 1.9 of 4.5 degrees; the hold, seated at the key's release,
  then takes the craft back. Six taps turn it 0.27 degrees (0.05 a tap). Before B they turned it 3.9 to 9.1 degrees, because the wound-up lag kept pushing after
  each release, which is also what started the swing. With the state clamp a saturated demand reaches the stop in a tick or two, and six taps turn 2.8 degrees.
- Measurements only, B with C's switches (six taps from 55 s): hold seated at the ramp's end -0.39 deg; with the release at half authority as well -0.64;
  with the first-order nozzle as well -1.0. So on this craft the tap's own push (the lag's rise) is what limits it, more than the hold.

Other craft, in-process (`SteerTapProbeTests`, `Pivot2088Tests`, `PlaneHandling355Tests`; before = the same build with the limit off):

| Craft and input | Before | B | State clamp |
|---|---|---|---|
| Stock rocket, a 1 s full pitch press at 20 s: stop after the release (under 0.005 rad/s) | 2.37 s, 1 rate reversal, coasts 4.2 deg past the release | 2.13 s, 1 reversal, 3.5 deg | |
| Stock rocket, six 0.2 s pitch taps from 20 s: turn | 2.57 deg, settled 1.0 s after the last, 1 reversal, 100 ticks on the 3 degree stop | **1.42 deg**, 0.77 s, 2 reversals, 66 ticks | 2.12 deg, 0.97 s, 1 reversal, 74 ticks |
| Stock rocket, plan 2088's steer (0.5 rad/s for 0.5 s from the pad): settled turn | 1.25 deg, 1 reversal, undershoot 0.003 deg | 0.86 deg, 1 reversal, 0.006 deg | |
| Stock plane (`Aeris 4A`, plan 355's fixture), full back stick for 0.5 s, assist on | pitch 14.4 at release, highest 26.7, lowest after 8.5 | 14.4, 26.7, 8.4 | |
| Stock plane, sideslip from 5 degrees, assist on | first swing -4.8, other side 1.09 | the same | |

- A saturated craft stops a little sooner after a release (2.4 to 2.1 s on the stock rocket) and nothing rings. The plane is unchanged: its axes are the
  surfaces', whose authority is in the limit.
- **A tap is weaker on every craft**: the stock rocket's six taps turn 1.4 degrees where they turned 2.6 (the state clamp: 2.1). Nothing is delayed: the rise
  is the 0.15 s lag's, as before for a demand inside the capacity.

**Chosen: the state clamp** (it keeps the tap and stops the swing; taps are the main way to steer). The "state clamp" rows above were measured with the
switch before it became the code; after the switch was made the code path, the quick tier and the steering, SAS, gimbal and stress classes were rerun (below),
but the harness rows were not run again. The single press at 60 s with the state clamp settles in 2.3 s; its six taps from 48 s were not measured.

### Test changes (B)

- New, fast: `ControlHandover2083Tests.A_saturated_press_does_not_wind_the_lag_up_past_what_the_craft_can_make`: a key held on a craft that asks for 3,140
  times its wheels' torque never has the lag above the capacity, reaches the capacity within two ticks of the press (the state clamp), and five ticks after the
  release (assist off) the torque has fallen as the lag alone falls (before: full torque for 1.2 s after the release).
- With the state clamp as the code: `dotnet build Periapsis.sln --no-incremental` 0 warnings; quick tier three `Passed!` lines (ModHost.Native 567, Data
  1,388, Sim 6,248), 0 failed; the steering, SAS, gimbal, rover, pivot, stress and plane classes 180 passed, 2 failed (the two `PlaneHandling355Tests` that fail
  on the branch point).
- No expectation moved. `SasHold2062Tests`, `SasOvershoot436Tests`, `ControlHandover2083Tests`, `Pivot2088Tests` (its steer settles at 0.86 degrees, was 1.25;
  the test asserts the undershoot and the reversals), `GimbalEndToEndTests`, `RoverRollInputTests`, the stress classes: pass unchanged.
- `PlaneHandling355Tests`: the same two fail as on fix A and on the branch point, with the same numbers (overshoot 12.4 degrees, sideslip 1.09).

Verification (B):
- `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors each.
- Quick tier: three `Passed!` lines (ModHost.Native 567 passed, 8 skipped; Data 1,388; Sim 6,248 passed, 1 skipped), 0 failed.
- Targeted, install tier included (the classes of A's list and `ControlAuthority`): 1,463 passed, 5 skipped, 7 failed. The seven failures are the seven of fix A and of the branch
  point: two `PlaneHandling355Tests`, one `JetAltitude368Tests`, four `ScanCoverageFlightTests`.

## Proposed, not done (C)

**C. Taps that turn the craft.**
- Seat the hold when the craft has stopped turning after a release (the measured rate under a small threshold, or the release ramp's end with the rate loop
  still in charge until then), not at the key's release; the original locks its hold after the rate has come down.
- Make the release's deceleration a share of what the craft can do (tried at half: `PERIAPSIS_X_RELEASE_SHARE=0.5`, e5: six taps turn 3.6 degrees against
  1.8, no tick at a stop), never more than its capacity; keep 0.3 rad/s^2 as the ceiling.
- Read `gimbalResponseSpeed` as the original does. This needs an observation in the original (time a nozzle's swing for a step command at speed 15: a first-order
  response reaches 95 % in 0.2 s whatever the range, a rate limit takes range / 15 s). Until then the first-order reading is the safer one: it has no rate limit
  to cycle against. Apply it per nozzle, not through the widest cone.
  These change the feel of every craft and are the owner's to judge in the head.

Open design choice (default: as the original): with A in, a full key press on this craft still uses the whole gimbal at once, as the original's keyboard does.
No authority limit for big craft is proposed.

## Open

- Whether the original, with these mods, survives the same press is not measured here; the claim rests on the load being one the frame invents.
- The owner's "keeps oscillating" input at 10 km was not reproduced as an endless swing at exactly 48 s (the train settled there before B too); it was at
  55 s and 60 s.
- The frame turns the craft with its own point masses; the physics turns it with one scalar inertia. The joints are charged for the frame's rotation, which
  on the stock rocket is 14 % faster than the craft really turns. Making the physics use the same inertia is a change of flight, not of this plan.
- The gimbal's side force is sized from the torque the step applied; the physics deflects the whole thrust by one angle (the widest cone's), so the sideways
  push it applies to the craft is not exactly the sum of these forces when engines have different cones.
- Tap feel after B and C: only the yaw train of six 0.2 s taps at 55 s was run with the switches; 0.05 s taps, pitch, other spacings and other craft were not.
  The hold still brakes the last of the turn at full authority when it seats on a moving craft (e5).
- The self-sustained swing was seen in the harness (hosted aerodynamics, and k5 with ours); the in-process probe with a wide slewed gimbal settles. The
  threshold between the two was not mapped.
- Plan 2083's "struts make the craft jolt on steering" was not examined (no strut crosses the failing joint in today's craft).
- The bench craft (`tools/bench/restock-moho-lander-multi-vessel.craft`) is an older edit with other engines; it reaches 99.6 % at `MK1Fuselage` on the same taps.

## What fix B's change holds

- `sim/Physics/FlightControls.cs` (the state clamp after the lag, the predictor's comment), `sim/Physics/ControlHandover.cs` (`ClampLag`, the switch list),
  `tests/Periapsis.Sim.Tests/ControlHandover2083Tests.cs` (one test), this document.
- Experiment switches left, all off by default, for C: `PERIAPSIS_X_HOLD_SEAT`, `PERIAPSIS_X_RELEASE_SHARE`, `PERIAPSIS_X_GIMBAL_EXP`,
  `PERIAPSIS_X_GIMBAL_RANGE_SCALE`, `PERIAPSIS_X_GIMBAL_SPEED` (the in-process probe).

## What fix A's commit holds (`bb1d0537`, branch `2093-lander-lean-wobble`)

- `godot/Scripts/Harness/Harness.cs`: `PERIAPSIS_LAUNCH_TAPS`, `PERIAPSIS_LAUNCH_SAS=0`, `PERIAPSIS_LAUNCH_TAP_TRACE_SECONDS`, `PERIAPSIS_LAUNCH_TAP_JOINT`, the
  report's `launchTaps`, `tapTraceColumns`, `tapTrace`.
  The trace's joint columns are now `joint`, `jointThrustAndControl`, `jointAeroOnly`, `alpha`, `rootMomentLeft`, `jointParentAndStruts`.
- Fix A: `sim/Physics/JointStressSolver.cs`, `sim/Presentation/DemoFreePlaySession.Stress.cs`, `DemoFreePlaySession.cs` (the mounts kept for the pass, the
  mount's part index), `DemoFreePlaySession.ExternalModules.cs`, `sim/World/ExternalModules.cs`, `sim/Physics/FlightControls.cs` (`GimbalMount.PartIndex`),
  `modhost/Runtime/NativeModuleProvider.cs`; tests in `JointStressSolverTests.cs` and `AeroStressFlightTests.cs`.
- `sim/Presentation/DemoFreePlaySession.Debug.cs`: `DebugStressBreakdown` (a joint's load split into thrust and control, and aerodynamics; needs
  `StressBreakdownWanted`), `LastStressAlpha`, `LastStressRootMoment` and three torque readouts.
- `tests/Periapsis.Sim.Tests/SteerTapProbeTests.cs`: the in-process tap probe (does nothing without its environment variables).
- Experiment switches kept for the follow-up measurements of B and C, all off by default (`SteerExperiment` in `sim/Physics/ControlHandover.cs`, used in
  `FlightControls.cs` and `DemoFreePlaySession.cs`): `PERIAPSIS_X_LAG_CLAMP` (B), `PERIAPSIS_X_HOLD_SEAT`, `PERIAPSIS_X_RELEASE_SHARE`, `PERIAPSIS_X_GIMBAL_EXP` (C),
  and `PERIAPSIS_X_GIMBAL_RANGE_SCALE`, `PERIAPSIS_X_GIMBAL_SPEED` (the mod's gimbal patch for the in-process probe, which applies no patches). To be removed
  when B and C are decided.
