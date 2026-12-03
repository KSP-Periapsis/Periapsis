# Plan 1860: a mod wheel's spring (Firespitter gears carry the weight?)

Branch `1860-mod-wheel-spring` from `1856-firespitter-thrust` (90d6fb65). Picks up plan 1856's open cause: the mains of the Firespitter wheel plane
carry 2 to 6 N each, because the stand-in hands the gear's file spring (0.1 N/m mains, 1 N/m nose) to the sim unchanged.

## Goal

Find the physically correct mapping from the value a mod writes into the stand-in WheelCollider to the sim's spring and damper, implement it in one
place, and measure the 1854 wheel scripts on `tools/bench/firespitter-wheel-plane.craft`.

## What the mod writes (Firespitter source, public, call sites only)

- `FSwheel` sets the collider's suspension only from its own fields `suspensionSpring`, `suspensionDamper`, `suspensionTargetPosition`, and only when
  they are set (>= 0) or `overrideModelSpringValues` is true. The biplane gear's part config sets none of them, so the values written are the model's
  own (the stand-in's `WheelCollider` node, which our data reads).
- `WheelList.updateSpring(spring, damper, targetPosition)` writes them to every collider as `JointSpring` with no multiplication: no mass, no constant.
- `FSwheel` sets `suspensionDistance`, `radius` and `mass` on the collider the same way (no scaling).

So the value in the stand-in is exactly what the mod writes into `WheelCollider.suspensionSpring.spring`.

## What Unity says (Unity manual and script reference, public docs)

- `suspensionSpring.spring`: "the stiffness of the spring ... expressed in Newtons per metre". Manual: "The default value is 35000 N/m, which simulates a
  normal vehicle" (per wheel).
- `suspensionSpring.damper`: "newton-seconds per metre"; manual default 4500 N s/m.
- `targetPosition`: a fraction (0 to 1) of `suspensionDistance`; 0 is full extension, 1 full compression; default 0.5.
- The pages do not say the spring is scaled by the rigidbody mass or a sprung mass. This is a hypothesis of the original's behaviour, not confirmed by
  any source read here.

## Why 0.1 N/m cannot be used literally

- Unity's own default for a normal vehicle is 35000 N/m per wheel. The sim's sag rule (`WheelSuspension.LoadSpringConstant`, sag 8 / ratio 28) gives
  the mains about 500 kN/m for the biplane's share of weight (about 9 kN) over 0.055 m of travel.
- The literal 0.1 N/m is about 5000 times softer than that. Taken literally, the mains give no support, which is what the 1856 probe measured.
- A scale on the mass (mass x 0.1 = 180 N/m for an 1800 kg craft) is still far too soft. No scale that is consistent with the Unity default was found
  in the sources read here.

## Decision

No mapping was implemented. The mapping cannot be determined from the files, the Firespitter source or the Unity docs: the only numbers that would fix it
are a measured reference (the stock Firespitter gear's behaviour in the original game, or the owner's observation of it). Choosing a scale now would be
a tuned constant, which AGENTS.md and plan 1817 both reject.

The conversion, once a reference exists, belongs where the sim reads a Unity WheelCollider's `JointSpring` (`modhost/Runtime/NativeWorld.cs`
for the stand-in, `NativeModuleProvider.TakeWheelDrives` for the read-back into `ExternalWheelDrive`), as one rule for all mod wheels. The external
wheel path in `sim/Presentation/DemoFreePlaySession.ExternalModules.cs` (`WithExternalWheels`) takes `SpringNPerMetre` as N/m today and has no ratio
(`SpringRatio` is 0 for mod wheels), so the sag rule cannot apply to them without that rule.

## Measured (this branch, no sim change: the numbers are plan 1856's on the same build)

The scripts were not re-run for this plan. The build is the same as 1856's (`90d6fb65`, no sim or modhost code change here), and the figures below are
1856's measurements (`-physics-hz 30`, runway site, the three mods). The 1860 brief asked for a re-run after a fix; there was no fix, so there is nothing new
to measure for the spring.

| Script | Result (1856) |
|---|---|
| wheel-hold (brake on) | 0.52 to 0 m/s, 0.53 m in 10 s, heading -1.40 deg: the plane does not roll under thrust in 10 s, so the brake is not measured |
| wheel-roll (brake off) | 0.40 to 0 m/s, 0.55 m in 10 s: holds on the hull |
| wheel-steer (throttle cut at 10 m/s) | 10.27 m/s to 0, 5.2 m in 10 s, heading -0.38 deg; the nose gear is off the ground, so steer has little effect |

Plan 1856's experiment with the stock sag spring for the mod wheels (ratio 28, temporary, reverted): the mains carry the weight, the plane reaches 3.9 m/s
and then lifts and hops (nose gear off, body pitching up under the thrust). The pitch-up hop is the thrust line (the engine at 2.0 m, below the centre of
mass), which is not measured here.

## Not done

- The mapping (owner decision or a measured reference, see above). No code change.
- Unit tests for the mapping: none, since there is no rule to test.
- Brake hold and roll distance under a working spring, and the steer heading change with the nose gear grounded: they wait on the mapping.
- The thrust-line pitch-up hop: not measured in this plan.

## Verification

- Quick tier on the worktree (`PERIAPSIS_KSP_INSTALL` set to the main install), see the report for the counts.
- No build warnings were introduced: the change is documentation only.

## Reader check (added after the coordinator's lead)

The lead suggested the `.mu` reader might assign the 19 collider floats in the wrong order. Checked by dumping the raw floats (`od`) of the
biplane gear and of stock and Firespitter gears from the modded copy:

- The friction block (floats 9 to 18) is Unity's default `1, 20000, 2, 10000, 1` on both friction curves of every Firespitter gear. That only holds
  for the order the reader uses (mass, radius, travel, centre, spring, damper, target, friction), so the reader's order is right.
- The stock gears' collider springs are 1 (`GearSmall`, `GearLarge`), not tens of thousands. No collider chunk of the stock or Firespitter gears checked
  carries a spring of 35000 or tens of kN/m, so the lead's premise does not hold for these files.
- The biplane gear's spring is 0.1 (its mass is also 0.1, matching the part config's `mass = 0.1`).

The spec row (`docs/02-mu-model-container.md`, row 29) gets this check as a `[C]` note. No reader code changed. The spring units (Unity's N/m as the
docs say, or a scale the original game applies) are still not established, so no mapping fix was made and the harness scripts give plan 1856's numbers.
