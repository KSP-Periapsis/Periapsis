# 381 task: hub highlight and moon craters

Read `docs/plans/381-hub-highlight-craters.md`, `docs/plans/339-body-terrain-look.md`, `349-flats-ksc-grass.md`, `372-orbit-relief.md`.

- `godot/Scripts/Hub/FacilityPicker.cs`: inflated additive highlight shader per mesh; `ForceHover`; `PERIAPSIS_HIGHLIGHT=flat`.
- `godot/Scripts/Hub/HubCheck.cs`: `PERIAPSIS_HOVER_SWEEP=1` step `Sweep` (near and far picture per facility).
- `godot/Scripts/GlobeShader.cs`: `moon_map` GLSL, `crater_soft`/`crater_bump`, `SetCraterLook`.
- `godot/Scripts/TerrainShader.cs`: soften `base`, add the bump to the far relief slope, new `crater_layer` (fresh small craters, sun-shaded large ones, pixel-size visibility).
- `godot/Scripts/BodyNodes.cs`: set the globe's crater look.
- `data/Geometry/TerrainShadingRules.cs` + `TerrainShadingRulesTests`.

Acceptance: sim/data build for net8.0 and netstandard2.1, godot builds, `dotnet test Periapsis.sln` two `Passed!` lines, hub sweep without failures, moon pictures before and after.
