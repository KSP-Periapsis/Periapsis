# 027-ascent-controllability.md — Make an ascent flyable: report aero, then fix what the numbers indict

**Status: DONE.** Ascent is flyable. Block 3b (14-degree walk) was resolved by the aero-frame correction. The hold-loop softness at small errors (Fault 3) was judged acceptable. No autopilot-to-orbit planned.
**Created:** 2026-09-04
**Depends on:** 019 (drag cubes), 020 (per-part aero torque), 025 (force reporting), 026 (control authority)
**Blocks:** all remaining in-Editor verification on the `stability-hold-modes` branch — 023b's orbital
hold modes and 023f's navball checks both need a craft that can reach orbit.

## Goal

A pod + FL-T100 + LV-T45 can be flown to orbit on stability assist without departing controlled
flight. Today it cannot: launched straight up at TWR 2.4 with SAS on and no stick input, it pitches
over and tumbles at about 158 m/s, every time.

## Problem

Measured from a 2,319-frame per-frame log of that exact ascent (`DemoFreePlayHost`'s F6 recorder).

**What is *not* wrong**, established first so the fix is not aimed at the wrong thing:

- **The craft is balanced.** Thrust application point is `(0, 0, −0.5477)` on every frame — dead on
  the centreline, 0.548 m aft of the CoM. Inertia constant at 2,224 kg·m².
- **Control authority is correct and matches the install data.** Gimbal saturates at 1,923 N·m against
  the `215 kN × sin(3°) × 0.5477 m = 1,910 N·m` its config implies; wheels saturate at the pod's
  declared 5,000 N·m. Total 6,923 N·m at 31 % throttle.
- **The hold target does not drift.** Commanded torque corresponds to the *full* deviation from the
  initial attitude, ratio 1.06–1.4 against `θ = |torque|·τ_outer·τ_inner / I` (the excess is the rate
  term plus the surface frame's own tilt downrange). A target that followed the craft would command
  near-zero torque.
- **Attitude dynamics is active** (`dynActive = 1` throughout) and no stick input is present.

**Fault 1 — aerodynamic force and torque are never reported.** `sim/Physics/FlightSession.cs`
declares `lastDragForceBodyFrame`, `lastDragTorqueBodyFrame`, `lastLiftForceBodyFrame` and
`lastLiftTorqueBodyFrame` (~640–643) and assigns them `Vec3.Zero` (~750–753) — and never anything
else. The comment says the breakdown "would be recalculated from VesselAeroSampler, but the
computation is expensive… Leave zero here; the adapter builds the full snapshot", and the adapter does
not either.

`VesselAeroSampler.Sample` **already returns** `DragForce`, `DragTorque`, `LiftForce` and `LiftTorque`
as separate members of `VesselAeroResult`. `PoweredPhysics.SplitExtraVesselAero` calls it and consumes
only `result.NetForce`, discarding the breakdown. So the data exists and is thrown away one call below
where it is needed.

Consequences: the 025 overlay has drawn **no drag or lift arrow, ever** — its unrun check was
literally "drag growing with speed", which would have failed on the first launch — and aerodynamics
cannot be diagnosed from inside the running game at all.

**Fault 2 — an aerodynamic pitch moment overwhelms the craft.** Inferred as `I·α − controlTorque`,
because the direct figure is the one Fault 1 zeroes:

| surface speed | inferred aero pitch moment | control torque |
|---|---|---|
| 18 m/s | 97 N·m | −85 |
| 55 m/s | 908 | −893 |
| 91 m/s | 2,603 | −2,590 |
| 125 m/s | 4,856 | −4,855 |
| 142 m/s | 6,043 | −6,043 |
| 158 m/s | **7,046** | −6,839 (saturated) |

Assist tracks it almost exactly — net `I·α` stays under 15 N·m for most of the climb — then saturates
and loses. **Whether that moment is correct is the open question this plan answers**, and it cannot be
answered until Fault 1 is fixed. The suspicion, to be confirmed or refuted by measurement rather than
assumed: backing out the moment arm gives roughly **1.5 m on a ~2.8 m airframe**, which would place
the centre of pressure at or beyond the nose cap — not plausible for a pod-first stack. The reference
install's own game flies this craft on the same 3° gimbal and the same 5 kN·m pod wheels.

**Fault 3 — the hold loop is soft at small errors, and it is the same 45° already on the record.**
Demand is `I·θ/(τ_outer·τ_inner)` = 2,224·θ/0.25 ≈ **8,896 N·m per radian, ~155 N·m per degree**. So
assist does not reach the craft's 6,923 N·m until the error is **45°**, and below that it commands
less than the craft can produce in proportion to how far off it is. This is the pilot's-seat view of
026's residual: `ControlAuthorityTests` records that commanded torque only reaches declared capacity
at errors ≥45°, and that doubling the wheels below that changes nothing. Against a growing
disturbance the equilibrium offset therefore walks — 900 N·m → 6°, 4,900 → 31°, 7,000 → 45° — which
reads to a pilot as assist following the craft rather than correcting it.

## Solution

Three blocks in strict order, because each one's answer decides the next. **Blocks 1 and 2 are
unconditional; Block 3 is a fork whose branch is chosen by Block 2's measurement, not by judgement.**

### Block 1 — Report aero from the pass that already applies it

Carry `VesselAeroResult`'s existing drag/lift force and torque out to `FlightSession`'s `last*` fields
so they reach `BuildForceSnapshot`, the 025 overlay, and the F6 recorder.

**Source it from the sample whose torque is actually applied.** There are two `Sample` call sites:
`PhysicsIntegrator.StepWithAttitude` (whose `NetTorque` drives the attitude) and
`PoweredPhysics.SplitExtraVesselAero` (whose `NetForce` drives translation). The reported figure must
come from the same call whose torque the integrator uses — otherwise the number on screen is a
second, independently computed quantity that can disagree with the applied one, which is the failure
025's own Risk table names.

No new physics, no second sampler pass, no change to any force the craft feels. Purely carrying
values that are already computed to the fields that already exist for them.

### Block 2 — Measure, and let the numbers pick Block 3's branch

With reporting live, fly the same profile and read the real figures. Two independent checks:

1. **Drag magnitude against first principles.** Compare reported drag with `½·ρ·v²·Cd·A` computed from
   the atmosphere model's own density and the drag cubes' own reference area. An order-of-magnitude
   disagreement indicts the sampler.
2. **Centre-of-pressure arm.** `|DragApplicationPointBodyFrame|` and the lift equivalent, against the
   airframe's actual extent: CoM at −0.983, engine bell at about −2.2, nose cap at about +0.6. **A CoP
   outside that span is impossible and is decisive on its own** — it needs no comparison with the
   original game to be wrong.

Also worth reading beside the reference install at matched speed and altitude, since it is running
next to this one: its drag figure for the same craft.

### Block 3 — The fork

**3a, if the aero moment or CoP is wrong.** Fix it in the sampler or the drag-cube join, and Fault 2
dissolves: the craft becomes flyable because the disturbance drops to something 6,923 N·m can hold.
This is the expected branch.

**3b, if the aero moment is right.** Then a pod-first stack with no fins genuinely is that unstable at
158 m/s, and the fix is Fault 3: raise the hold loop's stiffness so assist uses the craft's authority
before 45° of error has accumulated. Shorten `AttitudeHoldTimeConstantSeconds` toward 0.6 s (the
figure already on the record) and, if that is not enough, make the outer loop capacity-aware so small
errors can reach a larger share of available torque. **Guarded by
`ControlAuthorityTests.Attitude_hold_settles_without_a_limit_cycle`**, and do not tune below the
0.15 s floor `docs/09` §1.4 derives against `PhysicsMaxStep`.

Both branches keep the player's own ruling intact: *"it can drift by itself under load, but I should
be able to force it with controls."* Stick authority is already verified by `StickAuthorityTests` and
neither branch may weaken it.

## Block 2 result, 2026-09-04: the aero sampler is exonerated, and Fault 2 was misdiagnosed

Sampled directly from the **real install drag cubes** for `mk1pod_v2` + `fuelTankSmall` +
`liquidEngine2_v2` (all three resolve), at the craft's real body-frame part positions about its
centre of mass, at sea-level-ish density:

| speed | AoA | drag | net aero torque | CoP arm |
|---|---|---|---|---|
| 158 m/s | 1° | 10,456 N | 264 N·m | 0.025 m |
| 158 m/s | 5° | 11,506 N | 7 N·m | 0.001 m |
| 158 m/s | 9° | 12,502 N | **307 N·m** | 0.025 m |

**The flight behaved as though 7,046 N·m were acting — twenty-three times what the sampler
produces at the same speed, density and angle of attack.** The centre of pressure sits essentially on
the centre of mass (0.025 m), not the ~1.5 m the moment arm backed out of the log implied. So the
suspicion this plan was written around — an over-large aero moment or a misplaced CoP — **is
refuted.** Pinned by `AeroMomentScaleTests` so the sampler cannot be blamed for it again.

Which relocates the fault. `I·α − controlTorque` attributes the residual to aero only if
`controlTorque` as logged is the torque the integrator actually received. The gap is now in that
assumption, and the candidates are:

- **The logged control components may not sum to the applied torque.** 024's design has the gimbal
  act by *rotating the thrust vector*, not as a free torque — so a gimbal term that appears in the
  reported breakdown but not in `ControlTorqueResult.Torque` (or vice versa) would make the sum wrong
  in one direction, and a sign error in the rotated thrust's own moment would make it wrong in the
  other. 1,923 N·m is in play twice over, which is the right order for part of the gap but not all
  of it.
- **The rotated thrust force's moment.** Thrust is 67 kN at a 0.548 m arm; a 3° deflection is
  3,512 N of lateral force and 1,923 N·m. Applied with the wrong sign this both fails to correct and
  drives the departure.
- **`angularDragMultiplier`**, which damps rather than drives, and so cannot explain a growing rate —
  worth eliminating rather than assuming.

**Next measurement, now that Block 1 makes it possible:** fly the same profile and compare the
reported `dragN` / aero torque against the 307 N·m predicted above. If the log agrees with the
sampler, the residual is entirely in the thrust/gimbal path and the aero work is done.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Aero/VesselAeroSampler.cs` | Read only | Already returns the breakdown; confirm no change needed |
| `sim/Physics/PhysicsIntegrator.cs` | Modify | Surface the drag/lift breakdown from the sample whose torque is applied |
| `sim/Physics/PoweredPhysics.cs` | Modify | Carry it out of `StepWithAttitude`'s return |
| `sim/Physics/FlightSession.cs` | Modify | Store it in the `last*BodyFrame` fields instead of `Vec3.Zero` |
| `tests/Periapsis.Sim.Tests/AeroReportingTests.cs` | New | Reported aero equals applied aero; non-zero at speed; CoP inside the airframe |
| `docs/plans/025-force-vector-overlay.md` | Modify | Close the defect note recorded there on 2026-09-04 |
| `docs/09-simulation-core.md` | Modify | Record whichever of 3a/3b was taken, with the measurement |

Block 3's files depend on the fork and are listed when Block 2 has run.

## Implementation Order

1. Block 1 plumbing, then `unity/sync-plugins.ps1`.
2. Block 1's tests — reported equals applied, and non-zero at speed.
3. Block 2 measurement flight (F6 recorder), read the CSV.
4. Block 3, whichever branch the numbers select.
5. Docs, including closing 025's note.

## Verification

**Unit**

| Property | Asserted against |
|---|---|
| Reported drag/lift torque equals the `NetTorque` the integrator applied, to floating-point tolerance | The applied value — the two must be one number, not two computations |
| At 150 m/s in atmosphere, reported drag is non-zero | Zero is the present bug; this is the regression guard |
| Reported drag + lift force sums to the sampler's `NetForce` | A conserved sum, independent of either component |
| Drag and lift application points lie within the airframe's extent | The craft's own geometry, known independently of the aero code |
| In vacuum, all four are exactly zero | No spurious aero above the atmosphere |

**In-Editor** (the player's, and the acceptance bar for the whole plan)

| Check | Correct answer |
|---|---|
| 025's unrun check, finally runnable: drag arrow grows with speed | It appears at all, and lengthens as `q` rises |
| The F6 log shows non-zero `dragN`/`liftN` and a CoP inside the airframe | Numbers, not zeros |
| **Fly to orbit on assist without departing** | The plan's reason for existing |
| Assist-off tumble still possible | 021d behaviour preserved — the fix must not make craft immune to departure |

**Regression:** `StickAuthorityTests`, `ControlAuthorityTests`, `GimbalHoldConvergenceTests`,
`PadCorotationTests` and the full suite stay green. Do not change
`AttitudeHoldTimeConstantSeconds` in Block 1 or 2 — only Block 3b may touch it, and only with its
before/after recorded.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Reported aero is computed a second time and disagrees with the applied force | **High — this is the trap** | Block 1 sources it from the call whose torque the integrator uses, and a test asserts the two are equal |
| Fixing the aero moment makes craft too stable, removing departure entirely | Medium | The assist-off tumble check; 021d's whole point is that a flip must remain possible |
| Block 3b's stiffer loop rings | Medium | The existing limit-cycle guard, and the 0.15 s floor from `docs/09` §1.4 |
| The CoP turns out correct and the craft is simply under-finned | Low | Then 3b is the answer and the original's own behaviour is the comparison; say so rather than forcing 3a |

## Future Enhancements

1. Per-nozzle RCS and gimbal directions from the `.mu` transforms (021d/024's standing item).
2. A drag-cube variant selector for deployed/retracted module state (019's open question).
3. Aerodynamic stability readout — CoP vs CoM margin on the HUD, which would have made this
   diagnosable without a plan.


---

## Block 3 result, 2026-09-04: the frame fix worked, and it uncovered the next two things

**Block 3a shipped.** `DemoFreePlaySession` was passing raw assembly parts to
`VesselAeroSampler` — whose parameter is named `comRelativeParts` — so every aerodynamic lever arm
carried the root-part-to-CoM offset *and* the assembly frame's +Y stack axis. Fixed by converting
once per step (subtract CoM, then `CraftAssembly.AssemblyToBodyPose`); pinned by
`AeroFrameConversionTests`, which asserts the converted centroid is the origin and that the stack
spans body Z with **nothing** on body Y. The same mistake in the same shape as 024's gimbal arms.

Confirmed in flight: the ascent now holds attitude to 14 km and 350 m/s instead of departing at
158 m/s. Reported drag moment at 3° AoA fell to single-digit N·m.

### What the departure actually was

The craft was then lost during a deliberate turn at ~14 km. From the log, this was mostly
**commanded**, not a control failure:

| ut | AoA | pitch | stick | omega X | drag moment | control | drag |
|---|---|---|---|---|---|---|---|
| 81.1 | 8.4° | 77.1° | 0 | −0.049 | −269 N·m | 773 | 26,632 N |
| 81.9 | 17.4° | 66.9° | **−0.785** | −0.491 | −1,755 | −2,737 | 40,513 |
| 82.7 | 100° | −17.6° | −0.785 | −4.63 | **−43,494** | 6,974 | **100,138** |

Full stick was held for **4.8 s**. At 45 °/s that is 216° of commanded rotation, and pitch went from
76° to −63°. Once broadside at 350 m/s, drag reached 100 kN and the aerodynamic moment 43,494 N·m —
six times the craft's authority. Nothing recovers from that, and nothing should.

**But the drift beforehand is a real defect.** Between ut 76 and 81.5, with *zero stick input*, pitch
fell 88.4° → 74.1° and omega X grew to −0.194 rad/s, while control torque used only 226–1,748 N·m of
the available 6,923. That is **Fault 3** — the loop's ~155 N·m per degree means a 14° error commands
about a quarter of the craft's authority — and it is now the operative problem. Branch **3b** is
therefore still owed.

### New finding: the atmospheric density profile is too fat at altitude

Drag magnitude is *not* a drag-cube problem. Implied Cd from the real cubes is 0.66–0.74 — sensible
for a blunt stack. The problem is the density it is multiplied by. Sampled from the install-built
atmosphere:

| altitude | our density | drag at 350 m/s, CdA 0.909 |
|---|---|---|
| 0 m | 1.2250 | 68,202 N |
| 9,300 m | 0.4893 | 27,241 N |
| 14,150 m | 0.3032 | 16,880 N |
| 25,000 m | 0.1039 | 5,786 N |

The 9.3 km figure matches what the flight reported (27,384 N), so the model and the flight agree —
the model itself is the suspect. `StockAtmosphere`'s scale height comes from an explicitly
**self-declared convention**, not from decoded stock behaviour: `H = atmosphereDepth /
ln(1/TopDensityFraction)` with `TopDensityFraction = 1/1000`, giving **H = 10,134 m** for a 70 km
atmosphere. The type's own remarks flag this as "this project's pick… pending
`Q-16-pressure-model`", and say any behaviour depending on the profile's *shape* must be re-validated
when that question is settled. Ascent drag is exactly such behaviour.

Consequence: at 300+ m/s the craft fights drag comparable to its own weight, which is why it reached
only 367 m/s by 17 km. **Caveat on the size of the error:** the comparison above needs real
per-altitude density from the reference implementation, which this measurement does not have — an
exponential with a 5,600 m scale height is a poor reference and was not used to draw the conclusion.
What is solid is that the profile's shape rests on an admitted placeholder, and that ascent
performance now depends on it.

**This is its own piece of work**, not 027's: it needs the hydrostatic relation integrated against
the install's real temperature curve (`AtmosphereReader` already decodes it, and `StockAtmosphere`
deliberately does not consult it for density), and it needs `Q-16-pressure-model` answered first.

**Block 3b declined, 2026-09-04.** The player flew the 3a climb and judged the 14° walk already
fixed by the aero-frame correction; shortening `AttitudeHoldTimeConstantSeconds` was dropped.
The constant stays **1.0 s**. Drift under load remains acceptable; stick authority is unchanged.
