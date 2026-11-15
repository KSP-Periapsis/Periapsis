# Plan 1718: solar shade rays spread over the panel face, and panels attached to their tank

**Follows:** plans 1703, 1707, 1710, 1715 (the solar shade rays, their harness scenario `solar-shade` and the daylight pictures). GitHub issue KSP-Periapsis/Periapsis#9.

## Problem

The owner's daylight pictures of plan 1715 showed two faults.

1. **The rays bunch.** On a panel that is edge-on to the sun, its beams came from a thin strip along one edge, and the bundle was wider than that edge. The cause is the sample grid. `SolarPanelShade.SampleOrigins` took the box axis most along the sun as the face normal, so an edge-on panel's face was spanned by its width and its thickness, not its length and width. The surface grid of the stock panels (`SunCatcherSurface.SampleGrid`) placed its outer points at two thirds of the half side, so the nine origins covered only two thirds (67 %) of the face's length and width.
2. **The panels float apart from the tank.** The test craft `tools/shade/four-1x6-ra2*.craft` put the four panels at y = 1.5 m, above the tank's top (its stack node is at y = 0.98 m), and the RA-5 dish at x = 1.0 m, 0.375 m off the tank skin (radius 0.625 m).

The rays are not the fault. The rays of one picture fan out only in perspective: the sun was behind the camera. Measured: every drawn ray, in the body frame and as the head draws it, is parallel to the sun within 0.000 degrees.

## Design

- `SunCatcherSurface.SampleGrid`: the outer points sit at `SampleSpread` = 0.9 of the half side, so the grid spans 90 % of each side (was 67 %).
- `SolarPanelShade.SampleOrigins`: the face is the two largest box sides, its normal the thinnest axis, whatever the sun does. `SampleReach` 0.9 (was 0.8). The sun parameter is no longer used to pick the face.
- Craft files: panels at tank mid-height (y = 0) on the skin (radius 0.625 m, the tank's node_attach); the dish on the tank's top stack node (0, 0.981725, 0) with identity rotation (its node points down, into the tank). In the cover craft the blocking tank `fuelTank_7` moves to (1.474, 0.849, 0), 1.2 m out from panel 0 toward the sun, as before.
- Harness `solar-shade`: the camera stands to the side of the sun (perpendicular to it), not on its side, so parallel rays read parallel. It also measures every drawn ray against the body-frame sun and against the scene's light (`drawn rays` entries in the JSON; failure above 0.5 degrees).
- Test `SolarPanelShadeTests`: `Plan1718_the_ray_origins_of_a_panel_cover_its_face_and_lie_on_it_whatever_the_sun_does` (sun square to the face, and edge-on along both in-plane axes: origins span at least 80 % of each side and lie within 2 cm of the face plane), and `Plan1718_every_drawn_shade_ray_is_parallel_to_the_sun_within_half_a_degree` (four panels, 36 rays, 0.5 degrees).

## Not in this plan

- The stock panels' surface grid (`SunCatcherSurface`) is changed in code but its spread on the real install mesh was not re-measured by a test (no install-backed test added); the harness uses the test craft's box path, not the stock surface.
- Whether a panel flush on the tank is shaded by the tank at grazing sun angles matches the original game: not checked against a stock picture.
- The dish's exact stock placement; the shape of the test craft is a harness fixture.

## Outcome

See `docs/plans/1718-solar-ray-grid-and-panel-attachment-task.md`.
