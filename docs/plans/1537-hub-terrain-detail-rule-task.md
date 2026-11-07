# Task 1537: the hub uses the terrain's on-screen detail rule

1. `godot/Scripts/Hub/Boot.Hub.cs`, `PoseHub`: set `_bodies.CameraFovDegrees = _camera.Fov` and `_bodies.ViewportHeightPixels = GetViewport().GetVisibleRect().Size.Y` before `_bodies.Update` (as `Boot.PoseNodes`).
2. `godot/Scripts/Harness/Tracking/TourCheck.cs`: `PERIAPSIS_TOUR_COMPARE` pairs of pictures compared into the report.
3. Measure: hub tour, base against branch alternately, GPU, render CPU, primitives, picture difference. Stop and report if visible detail falls.
4. Plan 1508's "Found, not changed" paragraph is closed by this plan.

Done when: the numbers are in the plan's Outcome, 0 new warnings in `godot/`, harness `tour` passes.
