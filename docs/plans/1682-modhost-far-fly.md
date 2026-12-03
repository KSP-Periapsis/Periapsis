# 1682: modhost: the assist flies by the aerodynamics mod's own surface authority, the command reaches it in the same tick, the player's stick reaches its input state; a turn on its forces

Branch `1682-modhost-far-fly` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1682-modhost-far-fly-task.md`. Follows plan 1681 ("Not done": authority, the late command, `FlightInputHandler.state`).

## Goal
With `PERIAPSIS_MODHOST_NATIVE_AERO=1`: (1) the stability assist sizes its surface command by the authority of the aerodynamics that flies the plane (the
mod's (FAR's) control surfaces when the hook is on), not by ours; (2) the command acts in the tick it is given, not one tick later; (3) the player's stick
and translation fill `FlightInputHandler.state`; (4) a `modhost/README.md` entry for plans 1673, 1681 and 1682 that says how to fly on the hosted
aerodynamics; (5) `-mods-aero-fly` flies a turn (bank 30 degrees, heading 90 degrees) and back to level on the mod's forces.

## Sources
The mod's published source: `FARControllableSurface.GetPotentialTorque` (the call the original's stability assist makes through `ITorqueProvider`: lift
slope x lift direction x maximum deflection x `vessel.dynamicPressurekPa` x area, crossed with the arm from `vessel.CoM`, into the reference transform's
axes, x pitch, y roll, z yaw, each times the surface's axis slider and location factor; kN m). The lag time constant field name `ctrlSurfTimeConstant` from
the DLL's metadata. No decompiled source.

## Changes
1. Provider (`NativeModuleProvider`): the mirror sets the active stand-in vessel's `dynamicPressurekPa` (0.0005 rho v^2) and `CoM` (new
   `ExternalVesselState.CentreOfMassAssembly`, the last physics step's). After the tick every mod module that is an `ITorqueProvider` (not the stand-ins'
   stock modules) is asked for its potential torque; the sum (x pitch, z yaw, y roll; kN m to N m) goes out with the load as
   `ExternalAeroForces.SurfaceAuthority`, with the modules' lag time constant (`ctrlSurfTimeConstant`, else 0.25 s [H]). `ReportSurfaceAuthority`
   (static, default on) is the before/after seam.
2. Sim: `ExternalAeroLoad.SurfaceAuthority`/`SurfaceTimeConstantSeconds`. `FlightSession`: on a load with an authority, the control law's surface authority
   (command scaling, trim limit, readout) is the mod's, scaled from the load's dynamic pressure to the sub-step's.
3. Same-tick command: the mod's load was computed with the command of the tick before. The session keeps two copies of the mod's surface lag
   (`ControlSurfaceState.ExternalLeadSame`/`Late`), one fed the command of this sub-step and one the command the mod saw, and adds the mod's authority times
   their difference as torque. For a linear surface this is exactly what the mod's surfaces would add had the command reached them in the same tick [P].
4. The player's stick into `FlightInputHandler.state` pitch, yaw, roll, X, Y, Z on the active vessel, from plan 1680's `ExternalVesselState.PlayerControls`
   (the pilot's axes in the original's signs, pitch negated; landed in parallel: this plan first added its own field with the same mapping and, on the
   rebase, took 1680's instead). Wheel steer is left as it was.
5. Harness `-mods-aero-fly`: the level pilot of plan 1681 replaced by a turn pilot (`AeroTurnPilot`; the same law as the test's `TurnPilot`).

## Outcome (2026-11-15)
**Authority [C]** (`The_assist_flies_by_the_mods_surface_authority_and_the_stick_reaches_the_input_state`, Aeris 4A held at 1,000 m, 200 m/s, AoA 2):
the mod reports 566.9 / 146.4 / 552.9 kN m (pitch, yaw, roll) per full command; ours measured 910.3 / 237.0 / 727.0. Measured mod torque change per unit
command (full command each way, held 60 ticks): 510.8 / 134.6 / 482.5, so the report is 1.09 to 1.15 times what the surfaces do. The law flew by
567.1 / 146.4 / 553.1. Correction to plan 1681's "Not done": ours is 1.3 to 1.6 times the mod's surface authority, not 4 times (4 was the whole-wing lift
ratio at a given angle of attack, plan 1673; the control surfaces are a smaller gap). Lag time constant read: 0.250 s.

**Input state [C]**: after stick pitch +0.5 (ours: nose down) and roll -0.25, `FlightInputHandler.state` read pitch -0.50 and roll -0.25.

**Hands-off hold [C]** (`With_the_mods_authority_the_assist_holds_the_attitude_hands_off_sooner`: released at AoA 3, half throttle, stick centred, 15 s):
nose under 1 degree from the release attitude after 9.74 s with the mod's authority and the same-tick command (peak 3.51 degrees, no overshoot) against
13.88 s with ours and the late command (peak 4.04 degrees, past the release attitude at 9 s and back to 1.14 at 12 s). An improvement, not the whole of the
slow trim: the remaining time is the mod's 0.25 s surface lag and the plane's own speed change at half throttle (its authority grows from 593 to
1,423 kN m as it dives and speeds up).

**Level (plan 1681's test, unchanged pilot)**: worst after 5 s 77.5 m height, 26.5 m/s airspeed, bank 0.1 degrees (77.4 / 26.4 / 0.1 before): that test's
pilot holds the stick on pitch, so the assist trim is not what it measures.

**Turn [C]**: test `With_the_hook_on_a_pilot_turns_the_plane_90_degrees_and_back_to_level_on_the_mods_forces` (session, 0.02 s steps): 4,545/4,545 steps
on the mod's load; max bank 34.1 degrees, heading turned 89.0, worst height error 48.3 m, wings within 0.6 degrees over the last 10 s, roll-out at 75.9 s.
Harness `editor-part-mods -mods-aero-fly` (Godot, from the hangar, `--max-fps 30`, low quality, a copy of the corpus install): **passed**, held 50 ticks
(3.0 s to build the voxel model), 2,681/2,681 released ticks on the mod's load, max bank 32.4, heading turned 88.8, worst height error 47.5 m, last 10 s
bank 0.46 degrees; at 30 degrees of bank AoA 7.7, lift 199 kN, 200 m/s held at 953 m. Pictures `aero-fly-turn.png` (mid-turn) and `aero-fly.png`.

Quick tier: three `Passed!` lines (ModHost 36, Data 1,349, Sim 6,137 / 1 skipped). `FerramAerospaceFromDllTests` one test per process: 11/11 passed. Build 0 warnings
(`modhost/Tests`, `godot/`, `--no-incremental`).

## Not done
- The same-tick correction assumes the mod's surfaces are linear in their command (true below stall; the mod's flap and spoiler modes are not modelled
  here) and uses the first module's lag for all of them.
- The authority is mapped pitch x, yaw z, roll y of the root part's axes onto our control frame's X, Y, Z as they are: right when the control part is the
  root (the stock planes); a craft controlled from another, turned part would need the turn between the two frames.
