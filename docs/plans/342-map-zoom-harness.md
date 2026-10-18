# Plan 342: closer map zoom on small bodies, faster map wheel, hub camera, harness check repairs

**Status:** DONE (2026-10-18). Godot head and shared `sim/` (Unity frozen). Branch `342-map-zoom-harness`.

## Requests (owner)

1. In the map (and the tracking station, which is the map in station mode) a focused small body looks tiny: allow zooming to about 1.5 radii from its centre.
2. Harness hygiene: `input` camera-distance and PageUp zoom-ratio checks, `deploy-debug` landing, `vessels` key hint; then run every scenario once.
3. Back to the space centre from a flight on another body: the hub camera must be the hub's own, level on the home body, at its default bearing; check flight to hub to flight on the home body too.
4. The scroll wheel in the station and the map zooms too slowly: a proportional step of 15 to 20 %.

## Changes

- **Map zoom floor.** `MapCameraRules.OrbitMinMetres(mapView: true, hasCraftFocus: false, radius)` is now `MapBodyMinRadii` (1.5) x radius, was a flat 700 000 m for every focus. A craft focus (and an unknown radius) keeps 700 000 m. The map and the station both clamp through this rule, so both get it (`MapView.FocusBody`, `Update`, `MapCamera.ZoomNotch`). A 13 km moon can be approached to 19.5 km; the home body (600 km) to 900 km (a body under 467 km radius now zooms closer than the old floor, a larger one stops a little farther out than 700 000 m).
- **Map wheel.** `WheelStepFraction` for a body or the open map is a flat `BodyWheelStepFraction` = 18 % (was 2 % scaled by display distance, down to 0.02 % near a small body). `WheelZoomMultiplier` is logarithmic there: in is 0.82, out is 1/0.82, so a notch in then out returns to the same distance. A craft focus keeps its linear 12 % (0.88 in, 1.12 out). System view (1.5e9 m) to a small moon's closest zoom (19.5 km) is 57 notches; at the old 2 % it was about 560 and slower still near the moon. Near the minimum the step is proportional to a distance that is itself small, and the clamp stops it at the floor, so it cannot overshoot.
- **Body focus pulled to the ground (found by the `input` check).** The `input` failures "camera must sit 720000 m from its target, it sits 599998 m" were a real bug from plans 333 and 338, not a stale check: `CameraClearance.Constrain` casts the line of sight from the target to the camera against the terrain, and with a body focus the target is the body's centre, so the whole line is "under the ground" and the camera was dragged to the surface (599 998 m from the centre instead of the framing distance) on the craft's own body. A target more than `BuriedTargetMetres` (100 m) under the ground is a body centre; the rule now leaves the camera alone. Unit test `A_target_deep_under_the_ground_is_a_body_centre...`.
- **Hub camera (request 3).** Reproduced the flow in `deploy-debug`: debug-land on the moon, flight menu Space Centre, then the camera's up against the home body's vertical at the pad (read from `CurrentPadInertialPosition`, not from the head), roll, the sign of up . vertical, the bearing from the flag pole against `CameraFramingRules.HubFlagBearingDegrees` (225), distance and pitch against the hub defaults; then Resume and (after the home landing) the flight camera's up again. At the current main every value was already correct (up 0 deg off, bearing 225.0, distance 676 m, pitch 30), so no defect of this build could be shown: the hub poses itself from the launch body and the pad (`PoseHub`, `HubOrigin`) and frames again on entry. The owner's symptom therefore either came from a build before plan 338 or from state the harness does not reach; to make the entry independent of the flight, `EnterHub` now also clears a pinned heading and a free view on the camera. The check stays as a regression guard (`hubFrom-moon`, `hubFrom-home` in `harness-deploy-debug.json`).
- **Harness repairs.**
  - `input` camera distance: the real bug above, fixed in code.
  - `input` PageUp/PageDown ratio: the scenario's product of per-frame multipliers differs from the flight's by the frames at the press and release edges (measured 0.040 vs 0.035 once, 7.135 vs 8.027 on a slow run). The check now allows the logarithm of two frames' worth of zoom plus 2 %, scaled by the run (`CameraInputCheck.Keys.cs`).
  - `deploy-debug` landing: (5, -60) is open sea since plan 333. The step now takes the first spot of a coarse grid of the home body whose drawn ground is 20 to 1500 m above the sea (`FindDrySpot`); (45, 20), which plan 338 used, was also found to be shallow sea (-3.4 m, not landed) when tried first.
  - `resources` (not in the owner's list, found by the sweep): the tool-rail check still expected Transfer, Docking and Vessels to be disabled with a roadmap tooltip; all six tools work, so it now requires every tool enabled and none naming a roadmap step (`ResourcesCheck.ReadRail`).
  - `vessels`: the hint is compared with the text built from the bound take-control key (`Hud.TakeControlKeyName()`), so a rebinding no longer breaks it.

## Verification

- Unit: `OrbitLines269Tests` (floor per focus, 18 % step, notch in then out), `CameraClearance333Tests` (body centre target).
- Harness: see Outcome.

## Outcome: every scenario once (this branch, run on 2026-10-18; temp saves, content-settings and game-settings under the scratchpad)

Pass means exit code 0 of `-harness <scenario>` (temp saves; non-visual scenarios at 960x540 with the shadows-off defaults of a harness game-settings file, per the owner's rule; visual and resolution-dependent ones at the default size or the README's 1600x900 / 1280x720).

**Pass:** selftest, pad-idle, launch, asymmetric-physics, terrain, asymmetric, site, shadows, grass, gearlights, contacts, atmosphere, docking, report, forces, decalfight, gimbal, surfaces, gimbal-sense, wheels, deploy, chute, linked, variants, heat, glow, sound, precision, navball, staging, warp, hud-layout, messages, rcs, turns, vessels, input, deploy-debug, map, tracking (both sizes), hub, pause, camera, quicksave, eva, smoke, plumes, editor-links, editor-nodes, editor-plane, boot, mods, partwindow, resources, mirror-parity, ascent, manoeuvre.

Reruns after a first failure, with the cause: `resources` failed on first run (stale rail check, fixed below, then passes); `partwindow` failed at the default size (the window is clamped by the screen edge: moved 25.3 of 30 px; passes at 1600x900 as the README says); `ascent` and `manoeuvre` were killed by this run's 500 s timeout (the machine was shared) and pass with 1500 s (manoeuvre at 1600x900 as the README says); `mirror-parity` and `editor-nodes` fail at 960x540 (pictures) and pass at the default size; `tracking` at 1280x720 failed once on its 30-vessel map-update timing (mean 5.4 ms against 3 ms while two other agents were rendering) and passed on the rerun; `mods` needs the fixtures folder `mods` inside the folder the fixture tool wrote.

**Fail:** `settings` (rebind phase): "the shared graphics category must hold the 1290 m shadow distance the slider middle means ... is 12540". Not touched by this plan (no graphics, shadow or settings file changed); the shadow-distance default or the slider rule moved in another plan and this check was not updated. Left for its owner; not run: the `settings` second phase.

**Not run:** `editor`, `editor-staging`, `editor-gizmo` need the files the Unity head's probes write (`-compare`, `-compare-staged`, `-compare-gizmo`); Unity is frozen.



Not done: Unity (frozen); a harness check for the map's closest zoom on a small moon (covered by the unit test; the `map` and `tracking` scenarios still pass with the new floor).
