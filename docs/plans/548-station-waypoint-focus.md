# 548 - "View in tracking station" frames the contract's waypoints

**Status:** done (owner report 2026-10-23: "'View in tracking station' on a survey mission does not zoom to the area where it is").

## Problem

Plan 508 moved the closest framing to 1.12 radii but left the camera tilt of plan 484 (pitch + 0.15 rad) in `MapView.AimAtWaypoints`. At 2.4 radii a tilt of 8.6 degrees is harmless; at 1.12 radii the surface is 0.12 radii from
the camera, so a site 8.6 degrees of arc from the point under the camera sits about 49 degrees from the view axis, outside the 30 degree half field of view. The focus (body) and the aim were right; the site was just off the
screen, so the station showed bare ground. The distance rule (1.12 + 6 x spread radians) was a guess that did not say what it kept on screen.

## Change

- `MapCameraRules.WaypointFrameRadii(spread, halfFov, nearest)`: the distance at which a point `spread` of arc from the middle appears 65 % of the half field of view from the screen centre (angle = atan(sin s / (d - cos s))), held
  between the nearest framing and 8 radii; sites that cannot all be on the near side show the whole globe from 8 radii.
- `AimAtWaypoints` looks straight at the middle of the sites (no tilt) from that distance.
- Harness: `mission-control` scenario, `BuildViewInStationSteps`: an accepted survey with three sites 10 to 15 degrees apart is selected in Mission Control and "View in tracking station" pressed; the check reads the focus body, the
  camera's angle to the sites' middle, the distance and that every site's marker is inside the view (`mc-station-view`).

## Outcome

Three sites spread over about 0.35 radians: camera at 1.61 radii, 0.0000009 degrees off the middle, all three markers on screen (561,331), (741,213), (424,428) in a 1152x648 view. Before the fix the same path at one site put the camera
at 1.12 radii, 8.6 degrees off the site (the geometry above puts it outside the view). Unit tests: `MapWaypointFrame548Tests`.
