# Plan 740 - target marker in the flight view

**Owner request 2026-10-29, approved; thresholds are owner values.**

## Problem
With a target vessel a few hundred metres off, it is a speck that is hard to find. The navball marker says where, not where on screen.

## Design
- `godot/Scripts/Ui/FlightTargetMarker.cs`: a HUD-layer control (under every panel). Once a frame it reads the target vessel's render snapshot position (`GodotFrames.Position`), projects it through the flight camera and draws a dot in `UiTheme.MapTarget` (the target pink of the map, the readout title and the navball marker) with the distance (`"412 m"`) beside it, dark outline for legibility.
- Shown only for a vessel target (`TargetKind.Vessel`) with `MinRangeMetres` (100 m: the craft itself is visible) <= distance <= `MaxRangeMetres` (1 km). Distance is the sim's (`TryGetTargetRelativeMotion`). Hidden when the position is behind the camera or off screen, with no target (or a body/waypoint target), and while the map is open.
- No per-part work: one vessel, one projection. A target docking port or part: the target is a vessel only in this build (there is no port-as-target state), so the dot sits on the vessel's origin; revisit if port targeting is added.
- Wiring: `Hud.TargetMarker`, updated in `Boot` beside the waypoint markers.

## Verification
`-harness targetmarker` (`VesselsCheck.TargetMarker.cs`, craft `Space Station Core`, `-site orbit`): pair spawned 400 m apart (`SpawnDockingPair` takes an optional separation); marker at the drawn target's projected position (<= 2 px) with the sim's distance; hidden with the camera turned round, at 2 km, at 50 m (every yaw) and with no target; shown at 900 m.
