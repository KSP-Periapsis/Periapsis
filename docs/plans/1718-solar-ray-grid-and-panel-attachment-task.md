# Task 1718: solar shade rays spread over the panel face, and panels attached to their tank

- [x] `data/Parts/SunCatcherSurface.cs`: the outer grid points at `SampleSpread` (0.9) of the half side, so the grid covers 90 % of each side (was 67 %).
- [x] `sim/Resources/SolarPanelShade.cs`: `SampleOrigins` takes the face as the two largest box sides (normal = thinnest axis, not the axis most along the sun); `SampleReach` 0.9 (was 0.8).
- [x] `tools/shade/four-1x6-ra2.craft` and `four-1x6-ra2-cover.craft`: panels at y = 0 on the tank skin (was y = 1.5, above the tank top); dish on the tank's top stack node (was 0.375 m off the skin); cover craft's `fuelTank_7` moved to (1.474, 0.849, 0).
- [x] `godot/Scripts/Harness/Flight/ShadeRayCheck.cs`: the camera stands to the side of the sun (perpendicular), not on its side; drawn rays measured against the body-frame sun and the scene's light (`drawn rays` entries; failure above 0.5 degrees); the three cases no longer expect every panel clear (the flush panels are shaded by their own tank at some sun angles).
- [x] `tests/Periapsis.Sim.Tests/SolarPanelShadeTests.cs`: `Plan1718_the_ray_origins_of_a_panel_cover_its_face_and_lie_on_it_whatever_the_sun_does` (3 cases: origins span at least 0.8 of each in-plane side, within 0.02 m of the face plane) and `Plan1718_every_drawn_shade_ray_is_parallel_to_the_sun_within_half_a_degree`.
- [x] Measured (harness `solar-shade`, base craft, `harness-solar-shade.json`): drawn rays 36 of 36 per case, worst 0.000 degrees from the body-frame sun and from the light, in all three cases. No failures; exit 0.
- [x] Harness `solar-shade`, cover craft: exit 0, no failures; panel `solarPanels4_2` reads 0.56 in upper-right (partly shaded by `fuelTank_7`; plan 1715 read 0.78 with the panels above the tank).
- [x] Quick tier: Data 1346 passed, Sim 6159 passed (1 skipped), 0 failed. Sim and Godot builds: 0 warnings, 0 errors.
- [ ] Not verified: the stock panels' own surface grid on the install mesh (`SunCatcherSurface` for `solarPanels4`) was not measured; the origins' coverage there is by construction (0.9 of the side) only.
- [ ] Not verified: the flush-panel grazing shade by the tank against a stock picture of a craft with 1x6 panels; the stock craft file comparison showed panels at their host part's height, not above it.
