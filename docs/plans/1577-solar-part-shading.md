# Plan 1577: solar panels shaded by the craft's own parts

## Problem

Owner, 2026-11-08: a solar panel behind other parts of the craft still makes its full charge. The original casts a ray from each panel's `raycastTransformName` toward the star, and while a part is in the way the panel makes nothing and its window reads "Blocked by <part title>" (localization key `#autoLOC_234994`, "Blocked by <<1>>"). Here `SolarPanelExposure` knew only the body occluder (eclipse) and the panel's facing.

## Design

- `sim/Resources/SolarPanelShade` (pure, no engine, ADR-002): a ray from the centre of the panel's box (its `DragCube`) toward the sun, in the vessel body frame, against the oriented boxes of the other parts (the boxes the ground contact and the drag occlusion already read). It returns the panels with a part in the way and the nearest such part. **[H]** the original hits the part's colliders, so each box is shrunk about its centre to 85 % (`BoxScale`) so a ray that grazes a round tank's corner does not count; a box that holds the ray's origin (a part the panel is mounted flush into), the panel's own part and launch clamps never block. A bounding-sphere test comes before the slab test. The answer is binary per panel, as the original's.
- `SolarPanelShadeCache`: the low-frequency check the owner asked for. The part boxes are measured once per part list; the rays are cast again when the sun direction in the body frame has moved more than 0.002 rad or the part list changed, and at most once per 0.25 s of simulated time (4 Hz), except at once when the part count changed or there is no answer yet (a stage press, first step). Never per part, per frame.
- `ElectricalSystem.StepPool(..., shadedPanels)`: a shaded panel still turns toward the sun (tracking) but adds nothing. Used by the physics step, the rails step (per sub-step, through the cache) and the catch-up step of other vessels (recast only when the sun has moved about 2 degrees on the craft).
- `GetSolarPanelExposure` carries `BlockedBy` (the blocker's catalogue title); `PartWindowModel.SunText` shows "Blocked by <title>" through the install's own text when its dictionary is loaded, after "retracted", "eclipsed" and "facing away" (those are the reason a panel makes nothing before a part is in the way).

The ray starts at the part's box centre, not at the model's `raycastTransformName`, because the shipped model transforms are not read yet; for a tracking panel the start does not move with its angle. A craft that shades a panel only with its own mesh detail (a truss, a thin antenna) is not seen: the boxes are coarse.

## Outcome

Tests: `SolarPanelShadeTests` (9: shaded and unshaded, clear off the ray, mounted-into and clamp never block, nearest named, `StepPool` with and without the shade, a tracking panel turning in the shade and making power once the sun is clear of the blocker, the cache's cadence, the window text, the cost). Quick tier plus `PanelEclipseTests`, `ElectricalSystem076Tests`, `PartWindowModelTests` pass.

Cost (`-harness physics-rate -rate-script idle`, `PERIAPSIS_FRAME_PROF=1`, `ec.panel-shade` scope, the harness JSON also carries `solarPanels`, `shadedPanels`, `panelsBlockedFacingSun`, `panelsMakingPower`, `panelShadeMeasurements`):

| craft | panels | shaded | blocked while facing the sun | rays cast in 10 s | `ec.panel-shade` mean / worst frame |
|---|---|---|---|---|---|
| Kerbal X | 2 | 1 | 0 | 2 | 0.0012 ms / 0.049 ms |
| 601-part bench craft (`tools/gen-big-craft.py`, 8 copies) | 16 | 13 | 5 | 2 | 0.0026 ms / 0.244 ms |

Unit bench (600 parts, 40 panels): one cast of every panel 0.2 ms, one measurement of every part box 1.1 ms (only when the part list changes, at most 4 times a second). The worst frame is the first one, which builds the boxes.
