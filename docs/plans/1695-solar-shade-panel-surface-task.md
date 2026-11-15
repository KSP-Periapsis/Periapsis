# Task 1695: solar panel shade from the panel's own sun-catching surface

- [x] `data/Parts/SunCatcherSurface`: nine samples of the module's raycast transform (or the tracking pivot's subtree when it names none) and the pivot origin, model frame.
- [x] `SolarPanelEntry.SunSamples` / `PivotPoint` filled by `SunCatcherSurface.WithSurfaces` in the session load; `EcVariableGenerator.SunSamplesLocal` / `PivotLocal` through `EcPoolSnapshot.Build`.
- [x] `SolarPanelShade.SurfaceOrigins`: the rays start from the surface, turned about the pivot by the tracked angle; `Compute` and `SolarPanelShadeCache.Update` take `trackingAngleOf`; a turned tracking panel is measured again.
- [x] `ShadeResult.ShadedBy`; `SolarPanelExposure.LitShare`; `PartWindowModel.SunText` "Sun: N% (shaded by X), r EC/s" via `#PERI_l4_pw_sun_shaded` in all seven string files.
- [x] Tests: `SolarPanelShadeTests` Plan1695 group (owner geometry unshaded, one-ninth share named, window text, tracking turn re-measured); `SolarPanelShadeInstallTests.The_stock_1x6_panel_names_a_sun_catching_surface_and_a_pivot`.
- [x] Fails before: with `SurfaceOrigins` disabled the owner-geometry test reads 0.67 (expected 1.0) and the one-ninth test 0.67 (expected 0.89).
- [x] Quick tier: Data 1346 passed, Sim 6123 passed (1 skipped, existing).
- [x] `dotnet build sim` and `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- [ ] Harness check: not run. No scenario builds the owner's FL-100 with a 1x6 at a set sun angle; `-harness physics-rate` covers the Kerbal X and the 601-part bench only.
- [ ] Not verified in the game: the picture of the owner's craft and the nine-ray cost in a real flight.
