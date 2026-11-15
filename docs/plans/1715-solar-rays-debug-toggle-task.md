# Task 1715: show the solar rays from the debug window, and retake the 1703 pictures in daylight

- [x] `godot/Scripts/SolarRayOverlay.cs`: the drawing of plan 1703 moved out of `ShadeRayCheck` (`Draw`, `Clear`, `AttachTo`, `Drawn`); the same colours, width and yellow cross.
- [x] `godot/Scripts/Ui/DebugWindow.cs`: "Show solar rays" checkbox on the Cheats page (`ShowSolarRays`), with `SolarRaysOn` and `SetSolarRays` in `DebugActions`.
- [x] `data/Strings/*.cfg` (en-us, de-de, es-es, fr-fr, pt-br, ru, zh-cn): `#PERI_cheat_solar_rays` and `#PERI_cheat_solar_rays_tip`.
- [x] `godot/Scripts/Boot.Debug.cs`: `UpdateSolarRays` draws at 10 Hz while the flag is on, clears once when off; called from the player's frame loop (`godot/Scripts/Boot.cs`, span `solar-rays`).
- [x] `godot/Scripts/Harness/Flight/ShadeRayCheck.cs`: warps out of the planet's shadow before the first case (`Warp`, 200x, give up at 8 s), fails in shadow or penumbra at every reading, camera on the sun's side, HUD hidden, `ecInShadow`, `sunShare`, `occluderBodyId`, `totalEcPerSecond` and per-panel `ecPerSecond` in `harness-solar-shade.json`.
- [x] `SolarRayOverlay` material `NoDepthTest`: the rays a part stops lie behind it from the sun's side and were hidden by the depth test (found on the cover craft's pictures).
- [x] Harness `solar-shade` in daylight, base craft: 12 of 12 readings 1.00 at sun share 1.000, no failures; the three pictures looked at (plan Outcome).
- [x] Harness `solar-shade`, cover craft: 4 readings blocked by `fuelTank_7` (0.78, 0.89, 0.78, 0.44), exits 1 by design; red rays and the yellow cross seen in its pictures.
- [x] Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): two `Passed!` lines, Data 1346 passed, Sim 6155 passed (1 skipped, pre-existing), 0 failed, 0 `warning CS` in the run.
- [x] Godot build (`godot/Periapsis.Godot.csproj`): 0 errors, 0 warnings.
- [ ] Flight toggle exercised in a live flight: not done (see plan Outcome).
