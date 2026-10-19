# 357 - Jet exhaust by engine type, plume size, landing gear brakes, low-speed surface chatter

**Status:** DONE (2026-10-19). Godot head and shared `sim/`, `data/` (Unity frozen, ADR-017). Branch `357-jet-exhaust-brakes`.

## Problem (owner)

1. Air-breathing jets (Juno, Wheesley, Panther, Whiplash, Goliath) drew the rocket plume. Their `EFFECTS` define smoke trails and, for the afterburners, a purple-blue flame; the owner's reference is that the Whiplash shows a purple/blue flame. The RAPIER follows its cfg per mode.
2. Flames wider than their nozzles (twin jets; the RAPIER's four chambers measured as the whole shroud).
3. Landing gear brakes too slow after touchdown.
4. (Added mid-task) Standing on the runway with SAS on, the elevons flutter.

## 1. Exhaust from the engine's own EFFECTS

`sim/Presentation/EngineEffects.Resolve(definition, secondary)`: per engine mode (a `MultiModeEngine` names the primary and secondary `engineID`; else the first engine module) the module's `powerEffectName`, `runningEffectName` and `spoolEffectName` are looked up in the part's `EFFECTS`. Each effect's particle entries (`MODEL_MULTI_PARTICLE` by `modelName`, `PREFAB_PARTICLE` by `prefabName`, one-shots left out) classify as:

| Entry | Look |
|---|---|
| `afterburner_flame` | `AfterburnerFlame`: purple-blue, short, narrow; the `emission` keys gate it (Whiplash: nothing below 16 % throttle, full from 50 %) |
| `afterburner_shock` | shock diamonds with the flame; alone (Panther wet) it is the afterburner flame |
| `shockExhaust_blue(_small)` | `ShockBlue` (RAPIER closed-cycle) |
| `shockExhaust_red_small` | `ShockRed` (RAPIER air-breathing) |
| `fx_smokeTrail_*`, `fx_exhaustSparks_*`, `fx_exhaustLight_*` | not a flame |
| `ks1/ks25/ksX_Exhaust`, `hydroLOXFlame`, `SRB_Large`, `IonPlume`, `Monoprop_*`, `fx_exhaustFlame_*` | the rocket looks as before (by propellant family) |

When the effects hold particle entries but none is a flame, the engine draws **no flame** (Juno, Wheesley, Goliath, Panther dry). A part whose `EFFECTS` hold no particles (the rockets, whose exhaust is the part's legacy `fx_` lines) keeps its propellant style, so every rocket looks as before. Jets also lose the rocket smoke puffs (the smoke runs from visible plumes).

Result (test `Each_stock_engine_shows_the_exhaust_its_effects_define`): Juno, Wheesley, Goliath, Panther dry: none; Panther wet: afterburner (anchored at `smokePoint`, shock diamonds); Whiplash: afterburner with diamonds; RAPIER air-breathing: red shock exhaust, closed-cycle: blue; Mainsail-type rocket: unchanged.

The snapshot carries the mode: `RenderPartSnapshot.EngineSecondaryMode` (from the vessel's `EngineModes`), and `PlumeNodes.Apply(..., secondaryMode)` switches colour and visibility when the player changes mode. The flame is anchored at the transform its effect names (`smokePoint` on the jets), else the engine's thrust transform.

## 2. Plume size

Width stays plan 322's bell exit; new here: the flame styles are narrower than the bell (`EngineEffects.WidthScale` 0.8) and shorter than a rocket's (`LengthScale`: afterburner 0.5, shock exhausts 0.4); a nozzle of a multi-nozzle engine is at most half the distance to its nearest neighbour's axis (the RAPIER's four chambers: bell 0.39 m read from the shroud, now 0.218 m, drawn 0.174 m, no overlap). The census (`plumes`) holds the drawn base radius to the bell with 0 error on every engine that draws a flame.

## 3. Brakes

**Cause.** `ContactElement.FromSpec` read `maxBrakeTorque` as kN.m only: `torque * 1000 / radius`. The stock Aeris 4A has three small gear (4 kN.m, 0.18 m wheels, rated load 10 t each): 22 kN a wheel, 67 kN for a 19 t craft. The brake was the limit, not the tyre; the part's own rated load shows the reading is too weak (its brake held 28 % of the grip of the load it is built for).

**Fix [H].** `GroundContactDynamics.BrakeForceLimit` = the larger of the torque reading and the grip of the rated load (`WheelFrictionCoefficient * maximumLoad`); the contact still limits it to grip at the load the wheel really carries (an anti-lock brake). The brake command is binary (> 0.5) and there is no brake-tweak percent in the data (`ModuleWheelBrakes` has `maxBrakeTorque`, `brakeResponse`), so none was added.

**Numbers** (`Aeris_stops_from_60_ms_on_the_runway`, runway, gear down, engine off, brake held from 60 m/s, distance integrated over the body-fixed ground speed):

| | Time | Distance | Mean deceleration | Peak |
|---|---|---|---|---|
| Before | 16.78 s | about 503 m | 3.57 m/s2 (0.36 g) | 3.69 |
| After | 8.00 s | 245 m | 7.50 m/s2 (0.77 g) | 7.77 |

The after figure is grip-limited (mu 0.8 on three wheels carrying 189 kN), aerodynamic drag included. Whether 0.77 g feels right is the owner's call; the single knob is `WheelFrictionCoefficient` (0.8, all wheel contact), or a separate braking mu if tyres should brake less than they corner.

## 4. Surfaces at rest

Not reproduced in the sim: Aeris on the runway, assist on, 10 s: surface deflection RMS 0.0000 degrees (`Aeris_at_rest_on_the_runway_with_assist_on_does_not_flutter_its_surfaces`; the trim integral also reads zero, and the control law already excludes wheeled craft on the ground). The remaining way to flutter is a small airspeed (a breeze, a creep) with tiny but non-zero authority, where any demand saturates the surfaces. Guard added: `ControlSurfaces.LowSpeedFade(q)` is 0 up to 20 Pa dynamic pressure and 1 from 100 Pa [H] (about 6 m/s to 13 m/s at sea level); below the start the surfaces get no authority (they relax to neutral, the trim integral resets), between it scales the command. The take-off roll test (`Take_off_roll_with_assist_moves_the_surfaces_smoothly`, full throttle to 299 m/s) has a largest one-step change of summed deflection of 0.207 degrees. If the owner's flutter is seen with a different cause (a held SAS mode, the head's own display of the surface), the report needs the situation.

## Verification

- Tests: `EngineEffects357Tests` (emission curve hand values, every named engine), `Brakes357Tests` (stop, rest, fade values, take-off roll).
- Godot `plumes` (Kerbal X to 30 km, plus `PERIAPSIS_PLUME_GALLERY=1` one close-up per engine kind): `fails` empty; census 57 engines, 79 nozzles, 6 nozzles without flame (Juno 1, Wheesley 2, Panther dry 1, Goliath 2), length over sqrt(thrust) 0.0161 constant per style, 0 order violations. Pictures: `effects-jet-{juno,wheesley,whiplash,panther-dry,panther-wet,goliath,rapier-air,rapier-closed,rocket}.png` in the run's `-out` folder.
- `dotnet test Periapsis.sln` with the install set: Data 1205, Sim 3221 passed, 0 failed.
- Not done: Unity (frozen); the dual-mode engine's mode switch in a live flight (the mode reaches the head through the snapshot; the gallery draws both modes by flag).
