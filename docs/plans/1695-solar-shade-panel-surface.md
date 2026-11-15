# Plan 1695: solar panel shade from the panel's own sun-catching surface

**Fixes:** owner bug, build 2026.11.15.19: a 1x6 sun-tracking panel on an FL-100 tank, the craft's nose about 10 degrees off the sun, the panels turned to the sun. One panel read
"Blocked by FL-100" with about a tenth of it visibly shaded; another with no visible shadow read 11 %, which is one of the nine rays.

## Problem

Plan 1677 cast its nine rays over the whole part's shape: the panel's box, its mounting bracket and its stowed base beside the tank. Most rays therefore started beside the tank
and met it. The rays also ignored the panel's tracking rotation. The original casts from the panel's `raycastTransformName` object, the surface that catches the sun, and that
surface turns with the panel.

## Design

- **Surface points** (`data/Parts/SunCatcherSurface.cs`, `[P]`). The module's `raycastTransformName` names the object the rays start from. The stock 1x6 (`solarPanels4`) names
  none, so the surface is the tracking pivot's subtree (`pivotName`, default `sunPivot`): the panel faces and the clamp that holds them. The base is a sibling of the pivot and is
  not in it. The surface's box is taken over its two largest sides, and nine cell centres of a 3 x 3 grid are written as the sample points (index 4 is the centre). Each point is
  carried up each object's own scale, rotation and translation to the model root (as `PanelTransformFan` does for directions). The pivot's origin is kept too.
- **Sim** (`SolarPanelEntry.SunSamples` / `PivotPoint` → `EcVariableGenerator.SunSamplesLocal` / `PivotLocal`). `SolarPanelShade.SurfaceOrigins` brings the nine samples to the
  body frame and turns them about the pivot by the panel's tracked angle, along the tracking axis the electrical step already uses. A panel with no samples keeps plan 1677's rays.
- **Tracking.** `SolarPanelShadeCache.Update` takes the tracked angle of each panel; a tracking panel that has turned more than 0.002 rad since the last measurement counts
  as a moved sun, so the answer follows a turn while the sun holds still. The session passes `TrackedAngleOf` (the panel tracking state). The catch-up path of other vessels
  passes no angles, so their tracking panels are cast at angle 0 [H].
- **Partial shade names the part.** `ShadeResult.ShadedBy` names the part that meets the most of a partly lit panel's rays. `SolarPanelExposure` carries `LitShare`, and the
  window reads "Sun: 62% (shaded by Mk1 Fuel Tank), 0.75 EC/s" (key `#PERI_l4_pw_sun_shaded`, seven languages). A fully blocked panel still reads "Blocked by ...".

## Outcome

Tests (`SolarPanelShadeTests`, new in this plan): the owner's geometry (an arm 1.55 m out past a tank drum, the bracket beside the drum, the sun 10 degrees off the nose) reads
100 % unshaded; a small part set across one of the nine rays reads 8/9 and is named; the window text for a partly lit panel; a tracking panel that turns is measured again with the
sun still. With the surface disabled (`SurfaceOrigins` returns false) the first test reads 67 % and the second 67 %: both fail before the change. `SolarPanelShadeInstallTests`
`The_stock_1x6_panel_names_a_sun_catching_surface_and_a_pivot` checks that the install's 1x6 yields nine samples and a pivot.

Not verified: the in-game picture of the owner's craft (no harness scenario builds an FL-100 with a 1x6 at a set sun angle); the cost of nine rays a panel in the game (the unit
bench in `SolarPanelShadeTests` is the measurement).
