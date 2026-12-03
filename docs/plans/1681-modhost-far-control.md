# 1681: modhost: the stick, trim and stability assist reach the aerodynamics mod's control surfaces; a pilot flies level on its forces

Branch `1681-modhost-far-control` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1681-modhost-far-control-task.md`. Follows plan 1673 ("Not done": control authority, in-tick angle of attack, the lift gap).

## Goal
With `PERIAPSIS_MODHOST_NATIVE_AERO=1`: (1) the stick, trim and stability assist deflect the aerodynamics mod's (FAR's) control surfaces, so a plane flying
on its forces can be flown level and turned; (2) follow angle-of-attack changes inside a tick if simple; (3) check the mod's lower lift against its wing
configs and units, and say whether it is plausibly how the mod behaves; (4) `-mods-aero-fly`: level flight at 1,000 m / 200 m/s with assist for 20 s.

## Sources
The mod's published source at `v0.16.2.0_Maskell`: `FARControllableSurface` (`FixedUpdate`, `AoAOffsetFromControl`: the deflection is the vessel's
`ctrlState.pitch/yaw/roll` times the part's location factors and axis sliders; gated by `part.isControllable`, the `obj_ctrlSrf` transform, a rigidbody and
`vessel.atmDensity > 0`), `FARWingAerodynamicModel` (`S = b_2 * MAC`, a lifting-line slope from the aspect ratio, `q = 0.0005 rho v^2` kPa, forces in kN).
The mod's own part patches (`FerramAerospaceResearch.cfg` in its GameData folder) for each wing's `b_2` and `MAC`. No decompiled source.

## Changes
1. `ExternalVesselState.SurfaceCommand` (pitch, yaw, roll in [-1, 1], control frame): the session's last surface command
   (`ControlSurfaceState.LastCommand`: the stick on a commanded axis, else the assist's demand and trim over the authority), controlled vessel only.
2. `NativeModuleProvider` writes it into the stand-in vessel's `ctrlState.pitch/yaw/roll` through `SurfaceSigns` = (-1, -1, +1), measured (below).
   The mod's control-surface modules then deflect as ours would; nothing else of the mod changed.
3. `Boot.ScriptedControls`: a harness pilot's controls replace the keys' for the frame (null otherwise).
4. Harness `editor-part-mods -mods-aero-fly`: held at 1,000 m, 200 m/s, AoA 3 until the mod's load flew 50 ticks, then released with assist on to a pilot
   (pitch from climb rate and height error, roll from bank, throttle from airspeed; the first frame stages the engines) for 20 s.

## Outcome (2026-11-15)
**Signs and axes [C]** (`The_stick_deflects_the_mods_control_surfaces_the_way_ours_turn`: hook on, assist off, held at 1,000 m, 200 m/s, AoA 2, full
stick each way for 60 ticks, the mod's torque about the CoM in the control frame). Before (signs +1): pitch moved the wrong way (-1,026 kN m for +2 of
command), yaw the wrong way (+269 for -2), roll right. After (-1, -1, +1): pitch +1,022 kN m (other axes under 0.01), yaw -269 for command -2 (roll
coupling 161, pitch 4), roll +965 (yaw 360, pitch 2). Each axis moves most on its own axis, in the commanded direction.

**Level flight on the mod's forces [C]**: test `With_the_hook_on_a_pilot_holds_the_plane_level_on_the_mods_forces` (session, 20 s, 1000/1000 steps on
the mod's load): worst after 5 s 77.4 m height, 26.4 m/s airspeed (the release dive's overspeed), bank 0.1 deg; AoA 5.5 deg, lift 175 to 201 kN against a
weight of 189.7 kN. Harness `editor-part-mods -mods-aero-fly` (Godot, from the hangar, `--max-fps 30`): **passed**, 50 held ticks (2.8 s to build the
voxel model), 600/600 released ticks on the mod's load, worst after 5 s 38.8 m height, 28.3 m/s airspeed, bank 0.07 deg; at 20 s 967 m, 221 m/s,
vertical -0.4 m/s, AoA 5.5 deg, surface command -0.45. A first pilot with the roll sign reversed rolled the plane past inverted; the bank read as asin
looked level while inverted (both fixed in the readout: atan2 against the top axis). Before this plan the plane on the mod's forces could not be flown at
all (plan 1673: trims at AoA -1 and sinks).

**Lift check [P]**: the mod's wing areas from its own patches (half-span x MAC): delta wing 8.44 m² (x2), structural wing 4.22 (x2), small delta 2.46,
winglet 1.82 (x2), elevons 1.16 (x2) and 1.58, control surface 0.95 (x2): about 37 m², against the parts' 9.0 units of stock lift coefficient. With the
mod's lifting-line slope for the delta wing (aspect ratio 3.3, sweep 26.6 deg: about 3.4 per radian) at AoA 5, `CL` about 0.29; at 1,000 m, 100 m/s
(`q` 5.4 kPa) that is about 57 kN before the mod's wing-interaction and downwash factors, against its measured 42.3 kN (plan 1673). The units hold:
`q` in kPa times m² is kN, the provider multiplies by 1,000, and in flight the measured vertical acceleration equals the load over the mass to
0.1 m/s² (test log). So the mod's lift is what its own formulas give for these areas: about a quarter of the stock model's (ours matches the stock
reference within 1.5 %, plan 1673), which needs about AoA 5.5 at 200 m/s for this 19.3 t plane, and a stall-limited (`CL` 1.6) speed near 70 m/s. That is
the mod's known character (stock planes need more speed and angle under it), not a units bug of ours [P: from the mod's published formulas and patches,
not from the original game running the mod].

## Not done
- Angle-of-attack change within a tick: not followed (the load is still computed once per tick and scaled by dynamic pressure). At the default 30 Hz tick
  and the pitch rates of this flight (under 5 deg/s) the change within a tick is under 0.2 deg; not worth a linearisation yet.
- The surface command is our control law's, scaled by our own surfaces' authority (about 4x the mod's lift): the assist under-asks the mod's surfaces,
  so trim is slow (the pilot's height error decays over about 10 s). A mod-measured authority would fix it. *Plan 1682: done (the mod's own potential
  torque); and the gap was 1.3 to 1.6x, not 4x: 4x is the whole-wing lift ratio, the control surfaces' authority differs less. The 10 s was mostly this
  test's pilot gains, not the authority (plan 1682 Outcome).*
- The command reaches the mod one tick late (the state is mirrored before the step that computes the new command). *Plan 1682: a lead torque delivers it in the same tick.*
- `FlightInputHandler.state` pitch/yaw/roll are left 0 (no corpus mod this layer runs needs them for this). *Plan 1682: filled from the player's input.*
