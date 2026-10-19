# 386 - SAS free roll, Up hold, landing aids, radar-altitude box, RCS translation check

**Status:** DONE (2026-10-19). Shared `sim/` and `data/`, and the Godot head (Unity frozen, ADR-017). Branch `386-sas-landing-aids`.

## Goal

Five owner requests, all about landing and flying with the navball:

1. A direction hold (prograde, retrograde, normal, radial, target, manoeuvre) points the nose and leaves the roll alone, so the solar panels keep facing the sun; the roll keys still work.
   Two extras the owner added mid-task: an **Up** hold (the local vertical) as a SAS button, and a surface **retrograde that swings to Up near touchdown** so the craft does not tip over when the velocity vector goes erratic; and on **touchdown any direction hold falls back to ordinary stability assist**.
2. Landing aids on bodies **without an atmosphere**: a red cross in the map at the predicted landing point of the vessel's path (body rotation and terrain height taken into account), a lighter cross for a planned node's path that reaches a surface (also into a moon's sphere of influence), and a suicide-burn timer (readout under the navball and a tick on the navball's burn arc).
3. The box above the navball shows the **radar altitude** by default; a click goes round radar altitude, sea level, heading. Small drawn icon in front of the two altitudes, none for the heading, no colouring, remembered in the settings.
4. Two failing tests on main (`TurnDirection278Tests.Translate_keys_push_the_craft_the_way_their_names_say`, "up" and "right"): is RCS translation thrust too low?

## 1. Roll stays free; Up; blend; touchdown

**Cause.** `StabilityHold.TryResolve` built a full look-rotation (nose plus an "up hint", radial out or normal) for every direction mode except the manoeuvre mode (plan 035 already used the shortest arc). The hold therefore fixed the roll too, and the craft rolled round to the hint.

**Fix.** Every direction mode (prograde, retrograde, normal, anti-normal, radial in/out, target, anti-target) now uses `StabilityHold.PointNoseAt`: the shortest rotation from the present attitude that puts the nose on the direction. The roll about the nose is whatever it is; the controller damps the roll rate and the player's roll keys (a commanded axis stays the player's) still turn it. The old `LookAt` and its degenerate-hint code are removed (a nose exactly on the up hint needed that special case only because the roll was being held).

**Up.** New `StabilityHoldMode.Up` (value 10, after `Manoeuvre`, so stored numbers keep their meaning). It needs only a position, not an orbital basis or a speed (`RadialOut` declines on a radial path and at rest), so it works on the ground and in a straight drop. A button "UP" in the hold column (after Radial In); `HudText.HoldButton` counts it as a directional mode.

**Retrograde blend.** For the surface views (Surface and Rover; not Orbit or Docking, whose retrograde is the orbital one) a retrograde hold takes `StabilityHold.LandingUpBlend(speed)` of the vertical: 0 at 3 m/s and over, 1 at 1 m/s and under, smooth-step between (`LandingUpFreeSpeed`, `LandingUpFullSpeed`). Below the speed that makes a retrograde direction real (`NavReference.ProgradeDefined`) it is the vertical instead of declining (it used to fall back to hold-current there). The blend is a spherical interpolation between the retrograde and the radial-out direction, applied to the nose only. `NavReference.ProgradeSpeed` exposes the speed the same way `ProgradeDefined` tests it.

**Touchdown.** `DemoFreePlaySession.NoteTouchdownForHold` (called first in `MaintainHoldAttitude`): on the step the craft first touches the ground (landed, or a wheel, leg or hull point loaded) after at least a second in the air, a direction hold becomes `Current`. The craft keeps the attitude it had at contact (the ordinary hold-current bookkeeping seats it), or, when its nose is within 10 degrees of the vertical (`TouchdownUprightDegrees`), is held upright. The SAS button already lights "SAS" for `Current`, which is the visible switch. A craft that starts on the pad or the runway keeps a mode chosen there (the air-time rule).

## 2. Landing aids (airless bodies only)

**Sim.** `sim/Orbit/LandingPrediction.cs` (new):

- `Predict(vessel, bodies, positions, velocities, sampler, startUt, endUt)`: walks the path with `ForwardOrbitPath.Sample` (256 samples; 64 missed a narrow sphere of influence; one recomputation with every body 12 ms) for the first sphere-of-influence change, looks for the ground in the body the vessel is in, then (when a patch follows) in the next body. it reads plan 384's `ForwardOrbitPath.Result.Patches` (the conic, entry and exit of each patch).
- `FindImpact(body, elements, from, to, sampler)`: steps the Kepler path (coarse above 4 % of the radius over the datum, where no terrain can be; fine inside, a third of the height over the ground per step of the speed), brackets the first crossing of `SurfaceQuery.ContactRadius` under the path, bisects it (48 iterations). The ground under the path is looked up in the **body-fixed** frame at each trial time, so the body's rotation during the fall and the drawn terrain are both in the iteration. The result is a `LandingSpot`: body, UT, body-fixed point, contact radius, speed against the turning ground.
- `SuicideBurn(body, elements, nowUt, spot, thrust, mass)`: flies a full-thrust retrograde burn (against the velocity relative to the ground, gravity at the place it has got to, 0.05 s steps, constant mass, which is the safe side) from a start time, to a speed over the ground under 1 m/s, and bisects the **latest start whose burn ends 5 m or more over the landing spot**. A shallow arc and a straight drop are the same case. `Late` when a burn started now already cannot, `Insufficient` when thrust over mass is under the gravity at the spot.

`DemoFreePlaySession.LandingAids` (new partial file) serves `LandingAidsState(Current, Nodes, Burn)`: the present path (from the primary's state vector, so a thrusting craft is right), each node's path from `ManoeuvrePlan.GetChainedStates` (stopping at the next node), and the suicide burn for the present path with the current stage's full thrust (`ThrustAtRadiusNewtons`) and the vessel's mass. Cached: at most every 0.4 s of real time, at once when the plan changes. A spot on a body with an atmosphere (`BodyRecord.AtmosphereTopAltitude`) is dropped, so a body with air shows nothing; a landed or crashed vessel has none. `FlightHudSnapshot` gains `SuicideBurn` and `LandingSeconds`; `HudText.SuicideBurnLines` and `SuicideBurnTickFraction` are the texts and the arc position.

**Godot.**

- Map: `Map/MapLandingMarkers.cs` (a flat 2D control: a dark under-stroke and a red cross, `UiTheme.MapLanding`; lighter for a node, `MapLandingNode`; hidden on the far side of the globe and off screen) and `Map/MapView.Landing.cs` (puts each spot on the drawn globe: the body's rotation now applied to the body-fixed point, the sphere's drawn radius). `MapView.cs` gets two lines (build, call).
- Flight: `Ui/LandingReadout.cs` under the navball where the burn lines sit (the burn lines move down under it while a node is selected): "SUICIDE BURN T-7.8s" (red under 10 s), "BURN NOW", or "THRUST UNDER GRAVITY", and "LANDING T-20.1s  246 m/s". `NavballView.SetLandingTick`: a short red tick on the right bezel arc at the burn-timer arc's scale (0 a minute out, 1 at the start), with its track drawn when no node draws the arc. The arc and its colours are plan 385's; this adds one block after it.

**Why the burn is flown, not a formula.** The first version used `v^2 / (2 (a - g sin(descent)))` times the sine of the descent angle. On a shallow arc (the apoapsis speed of a low orbit) it said the burn could wait until the craft was already past saving, because the braking turns the path downward under gravity. Flying the burn costs 25 short integrations per refresh and has no such case.

## 3. Navball box

`HudText.HeadingBoxMode` (RadarAltitude, SeaLevelAltitude, Heading), `NextHeadingBoxMode`, `HeadingBoxValue` ("1,235 m" under 1 km with one decimal, "123.5 km", "090°"). `GodotGraphicsSettings.HeadingBoxMode` (`headingBoxMode`, default 0, round-trips, a stray number reads as 0). `NavballView`: the heading pill takes a click (left button) and holds an icon in front of the text: `UiKit.RadarIcon` (an arrow down onto a ground line) or `UiKit.WavesIcon` (two waves), both drawn, none for the heading; the text and the pill's width follow the content and it is re-centred on the ball. No colouring. `NavballView.HeadingText` still returns the compass heading whatever the box shows (the `navball` scenario reads it); `HeadingBoxText` is the box. `Boot` sets the mode from the settings and stores a click.

The radar altitude is `FlightHudSnapshot.RadarAltitudeMetres` (the sea-clamped height over the ground, which over the ocean is the height over the water, as in the original); the altitude panel's "ABOVE TERRAIN" row (plan 337) is the drawn terrain and is unchanged.

## 4. RCS translation (the two failing tests)

**Not a bug in the thrust; a stale threshold.** Measured on `Kerbal 2` (15,573 kg, four RV-105 blocks of 1 kN, 24 nozzles after plan 380's variant rule): the speed gained in 2 s equals the fired nozzles' summed force over the mass to 0.1 % (`0.096 m/s` = `747 N / 15,573 kg * 2 s`; forward `0.120` = `932 N`). The fired force is `sum(T * duty * direction)`: a nozzle's duty is the projection of its push on the command (plan 029), so the force along the command is the sum of `T * projection^2` (750 N for left, right and up; 933 N if every aligned nozzle fired at full duty). The same test on the commit before plan 376 gave `0.106 m/s` for right and up, passing an absolute bar of 0.1 m/s by 6 %; plan 376's 0.25 alignment floor (it drops the four nozzles at 0.17 to 0.24, about 5 % of the force) and plan 380's nozzle set (9 to 4 per block) moved it to 0.096. The per-nozzle thrust is the part's `thrusterPower` divided over the active nozzles (`docs/09` says the figure is per part; no nozzle is dropped wrongly: 24 listed, none excluded, directions along each axis as expected).

**Test.** The absolute bar was an arbitrary figure with no margin. `Translate_keys_push_the_craft_the_way_their_names_say` now compares the speed gained with the fired nozzles' summed force (`RcsAllocation.Force` of the session's duties) over the mass (within 10 %) and keeps a floor of half the old bar (0.05 m/s). Forward, right and up all pass (0.120, 0.096, 0.096; expected 0.120, 0.096, 0.096).

**Not changed, and why.** Making every aligned nozzle fire at full duty would give the "total thrust along the axis" (933 N) but also fires a nozzle 75 degrees off the axis at full thrust, 97 % of it sideways, on any craft whose layout is not symmetric. The projection weighting is the plan 029 and 376 behaviour and the owner has not asked to change it. If a stronger translation is wanted, say so (the choice is the duty rule in `FlightControls.TranslationForce` and `RcsAllocation.Duties`).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Physics/StabilityHold.cs`, `StabilityHoldMode.cs` | Modify | Nose-only holds, Up, retrograde blend, `PointNoseAt` public |
| `sim/Presentation/NavReference.cs` | Modify | `ProgradeSpeed` |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Resolver arguments, touchdown switch, snapshot fields |
| `sim/Presentation/DemoFreePlaySession.Landing.cs` | New | `LandingAids`, spot in the inertial frame |
| `sim/Orbit/LandingPrediction.cs` | New | Impact finder, suicide burn |
| `sim/Orbit/ForwardOrbitPath.cs` | (none) | Uses plan 384's `Result.Patches` |
| `sim/Presentation/HudText.cs`, `FlightHudSnapshot.cs` | Modify | Box modes and texts, suicide-burn lines, snapshot fields, Up as a directional button |
| `data/Settings/GodotGraphicsSettings.cs` | Modify | `HeadingBoxMode` |
| `godot/Scripts/Ui/NavballView.cs`, `UiKit.cs`, `UiTheme.cs` | Modify | Clickable box with icons, tick, theme colours |
| `godot/Scripts/Ui/LandingReadout.cs`, `Hud.cs`, `Ui/FlightReadouts.cs` | New / Modify | Readout, UP button |
| `godot/Scripts/Map/MapLandingMarkers.cs`, `MapView.Landing.cs`, `MapView.cs` | New / Modify | Crosses |
| `godot/Scripts/Boot.cs`, `Harness.cs`, `LandingCheck.cs` | New / Modify | Settings hookup, `landing` scenario |
| `tests/...` | New / Modify | `StabilityHold386Tests`, `LandingPrediction386Tests`, `LandingAids386Tests`; `TurnDirection278Tests`, `StabilityHoldTests`, `GroundContactSessionTests` (lander gravity argument) |

## Verification

| Check | Result |
|---|---|
| Direction modes leave the roll (the turn has no part about the old nose) | `StabilityHold386Tests`, 7 modes |
| Up needs no basis or speed | test |
| Blend 1 at 1 m/s, 0 at 3, smooth, steady toward the vertical on the way down; off in the orbit views | tests |
| Held prograde in space with a roll: nose to prograde 2.9 deg, roll 2.3 deg from the shortest-arc attitude; then roll key: nose 3.8 deg, up turned 29.6 deg | session test |
| Descent with retrograde hold lands upright, hold becomes `Current` at touchdown (6.85 s), largest tilt after 4 s 0.12 deg | session test (legged lander, 0.6 m/s squared) |
| Landing point: radius, direction, speed against the Kepler state at the reported time; earlier it is above the ground | `LandingPrediction386Tests` |
| Rotation: body-fixed longitude = inertial longitude minus the rotation angle, to 1e-6 rad | test |
| Moon's sphere of influence: the spot is on the patch about the moon, radius 2e6 m | test |
| Terrain: four paths over the real moon map land at terrain 706 to 1,199 m over the datum; contact radius equals the sampler, path radius equals it to 0.1 m, above it 0.2 s earlier | test (install) |
| **Predicted spot against a real descent** (Kerbal X on the moon, 25 km, speed x 0.45, rails warp then physics): predicted terrain 5,375.8 m over the datum, speed 330 m/s; touched at the predicted second, **3.8 m** from the predicted point | `The_predicted_landing_is_where_the_craft_comes_down` (install) |
| Suicide burn flown by hand (0.01 s steps, independent code) from the start time: lowest height 1.26 m over the spot (margin 5 m, step differences); one second later it reaches the ground; stronger stage starts later; late is "burn now"; thrust under gravity reported | tests |
| Node path with a -700 m/s burn lands at t+413 s, 2,070 m/s; present orbit has none | session test |
| Atmosphere hides the aids | `HasAtmosphere` test (Godot: nothing drawn) |
| Box: texts, cycle order, settings round trip | `LandingAids386Tests` |
| RCS translation equals fired force over mass (0.120, 0.096, 0.096 m/s) | `TurnDirection278Tests` |
| Harness `landing` (`-site orbit`, `Two-Stage Lander`, 1600 x 900, temp saves and settings), pass | `landing.json`: box "36,127 m" with the radar icon (equal to the snapshot's radar altitude), click to sea level "39,999 m" with waves, click to "090°" with no icon and stored 2, click round to radar stored 0; readout "SUICIDE BURN T-4:30.9 / LANDING T-4:40.4  388 m/s"; one red cross in the map on the moon (impact in 277.6 s, terrain 2,838 m over the datum); with a path that just misses and a -350 m/s node, no red cross and one lighter cross |

Pictures (not committed): `landing-flight.png`, `landing-box-radar.png`, `-sea.png`, `-heading.png`, `landing-map.png`, `landing-map-node.png`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The 3 m/s and 1 m/s blend speeds, the 1 s air time, 10 degree upright rule and 5 m stop margin are `[H]` | Low | Constants |
| The suicide burn assumes a retrograde burn at constant mass and a spherical ground at the landing spot's height | Low | Safe side; the readout is an indicator |
| The prediction ignores drag (no atmosphere by construction), other vessels and thrust already applied beyond the present state | Low | Recomputed 2.5 times a second |
| `ForwardOrbitPath.Result` and the map files are shared with plans 384 and 385 | Medium | Additive changes, small hooks, separate files |
| `map` and `landing` harness runs end with a native crash at engine teardown (`map` does it without these changes too: background relief bake at quit) | Low | The reports are written before; exit code 139 is not a failure of the checks |

## Future Enhancements

1. A landing cross in the flight view (a marker on the navball or in the scene).
2. A suicide burn for a path that lands on a moon in a patch (needs the moon's thrust and gravity at the patch).
3. An "auto land" hold using the same prediction.
