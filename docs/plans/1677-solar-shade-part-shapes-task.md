# Task 1677: solar panel shade against part shapes, partial power

- [x] `SolarPanelShade`: part shapes from the mesh hull points (13-axis slab hull), drag box (85 %) only for a part with no hull.
- [x] 3 x 3 rays over the panel's own face; `ShadeResult` (`Blocked` when every ray meets a part, `LitShare` otherwise).
- [x] `ElectricalSystem.StepPool(..., panelLitShare)`; physics, rails and catch-up steps pass it; part window fraction scaled.
- [x] `SupportPointCache.TryHullOf` shared hull lookup.
- [x] Tests: `SolarPanelShadeTests` (edge share, round hull vs box, cost with boxes and hulls), `SolarPanelShadeInstallTests` (owner's scene with install parts).
- [x] Harness: `-harness partwindow` single-part shot, `-harness physics-rate` `partlyShadedPanels`; before/after on the 601-part bench craft.
- [x] Quick tier, targeted tests, 0 warnings.
