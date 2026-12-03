# 1888: MechJeb attitude at the circularisation burn (diagnosis; the NaN input is ruled out)

Branch `1888-mechjeb-attitude`, from `1880-mechjeb-sim-links` (5c432402). Not pushed, not merged.

## Goal

Find which input to MechJeb's attitude controller is NaN or zero during the circularisation burn of a full MechJeb ascent (Kerbal X, native
mod host), and fix the stand-in. Plan 1886 saw the attitude error jump from about 1 to 38 deg at ignition, `OmegaTarget` read `[NaN, 0, NaN]`
on every burn sample, and wheel torque saturate.

## What was added (this branch)

- `modhost/Runtime/NativeModuleProvider.Autopilot.cs`: `DumpTorqueProbe()`. One line each for the vessel's MOI, angular velocity, angular
  momentum and centre of mass; every gimbal's local position, engines' thrust, gimbal range, lock and `GetPotentialTorque`; every reaction
  wheel's torques; and the first manoeuvre node's `GetBurnVector` magnitude.
- `godot/Scripts/Harness/Editor/EditorCheck.AutopilotAscent.cs`: the controller line also logs MechJeb's `VesselState` fields that name a
  torque, an angular quantity or the CoM, plus the probe lines. `[ascent-sample]` gains `remainingDv=<m/s>` (`RemainingBurnMetres`, the
  first node's `GetBurnVector` magnitude; NaN before the node exists).

No stand-in behaviour changed.

## Run (probe run 1, the only run)

Launch: `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent -mod-log info`, full 60-entry list for
`PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30`, `--audio-driver Dummy`,
`-install <modtest-install>` (read only), fresh `-saves`, temp files under `C:/tmp/p1888-*`. Stopped by hand after
the burn samples (UT 11934) were written, because the run was past the question it answers; the remaining samples and the final orbit were
not taken. Final ap/pe: not measured.

## Burn samples (UT 11933 burn start, 1500 kN, stage 3)

| Quantity (MechJeb / stand-in) | Value |
|---|---|
| `MOI` (t m2), pitch, roll, yaw | 1549.27, 73.90, 1549.28 |
| `_controlTorque` (kN m) | 658.5, 15.1, 658.5 |
| `torqueAvailable` (kN m) | 679.3, 15.1, 679.3 |
| `_maxAlpha` (rad/s2) | 0.425, 0.205, 0.425 |
| `angularVelocity` (rad/s), at 11932 / 11933 / 11934 | ~0.01 / 0.44 / 0.35 |
| `CoM` (vessel frame) | (-0.0006, 15.48, -0.0015) |
| Gimbal `liquidEngine1-2` (local y 7.02), thrust 1500 kN, range 3 deg | pitch/yaw 664.3, roll 0.13 |
| Gimbal `liquidEngine2-2_v2` (local y 20.9), thrust 0 | 0, 0, 0 |
| Reaction wheel `mk1-3pod` | 15, 15, 15 |
| Node burn vector (m/s) | (788.9, 1141.8, -27.8) |
| `remainingDv` (m/s) at 11933 / last sample | 1388.10 / 1340.47 |
| `OmegaTarget` | [NaN, 0, NaN] |
| Attitude error (deg) at 11933 / 11934 | 52 / 38 |

## Finding

- **No NaN or zero torque, MOI, angular-velocity, CoM, gimbal or node input.** Every input the controller divides by (`MOI`, `_controlTorque`)
  is finite and non-zero on pitch and yaw during the burn.
- **`OmegaTarget` = [NaN, 0, NaN] is MechJeb's "no target" sentinel**, not a stand-in fault. MechJeb's `BetterController` checks
  `Ac.OmegaTarget[i].IsFinite()`, and with NaN it runs its own position PID. The controller's `_targetOmega` (0.43, 0, -0.15) and
  `_actuation` (-0.17, -0.01, 0.55) are finite in the same sample. Roll 0 is its roll control-range rule.
- **The failure is a real rotational kick in the sim at ignition.** The angular rate goes from 0.01 rad/s (coast) to 0.44 rad/s in one
  sample. The engine's thrust line (x = z = 0) passes through the CoM (x, z about 0), so the offset is not explained by the stand-in's
  geometry on paper. The sim's ignition torque (thrust application point, the engine's starting gimbal angle or its direction) is the next
  thing to check. That is a new plan.
- `remainingDv` falls from 1388 to 1340 m/s during the burn: the cutoff's input is live (reads NaN only before the node exists).

## Not done

- No stand-in fix (none was needed for the probed inputs).
- No full ascent to cutoff; no final ap/pe; the plan 1886 target (pe > 70 km, ap 80 to 120 km) is not checked here.
- Ignition kick cause: a new plan (sim torque at ignition).
- A unit or host test of the stand-in vessel's MechJeb inputs was not written; the probe route was used instead.
