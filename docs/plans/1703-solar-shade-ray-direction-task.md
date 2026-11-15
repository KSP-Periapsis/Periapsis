# Task 1703: solar shade rays start from where a deployed panel is

- [x] `sim/Presentation/DeployedSurfacePose.Of`: the deploy clip at its end over the stored node poses, keyed by path from the model root (with the owner path prefix).
- [x] `data/Parts/SunCatcherSurface`: `NodePose`; `Resolve` / `WithSurfaces` take the deployed-pose source; the gather and transform are path-aware.
- [x] `DemoFreePlaySession` passes `DeployedSurfacePose.Of` to `WithSurfaces` at load.
- [x] `SolarPanelShade.DebugRays` and the session's `PanelShadeRays` / `SunDirectionBodyFrame` / `PrimaryCentreOfMassBodyFrame` accessors (harness only; no game system reads them).
- [x] Harness `solar-shade` (`godot/Scripts/Harness/Flight/ShadeRayCheck.cs`, wired in `Boot.cs` and `Harness.cs`): turns the sun to three directions, extends the panels, draws the rays, writes `harness-solar-shade.json` and `shade-<case>.png`.
- [x] Craft files `tools/shade/four-1x6-ra2.craft` and `tools/shade/four-1x6-ra2-cover.craft` (the cover adds a tank between panel 0 and the upper-right sun).
- [x] Tests: `SolarPanelShadeInstallTests.Plan1703_the_deployed_1x6_surface_lies_out_from_its_stored_pose`; `Plan1703_four_deployed_1x6_panels_round_a_tank_are_all_lit_past_an_RA2_dish_on_the_side_away_from_the_sun`
  (fails from the stored pose: 0.67 by the dish); `SolarPanelShadeTests.Plan1703_a_part_behind_a_panel_never_shades_it_and_one_between_it_and_the_sun_always_does_from_every_direction`.
- [x] Harness runs: base craft 12 of 12 readings 1.00; cover craft panel 0 0.78 / 0.44 by `fuelTank_7`.
- [x] `known-bugs.md`: the panel's own shape still at its stored pose (open, below).
- [ ] Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): two `Passed!` lines.
- [ ] 0 new build warnings in `sim` and `godot`.
- [ ] Not verified: the owner's exact craft; the panel's drawn shape in its deployed pose; the load-time cost of the clip sample.
