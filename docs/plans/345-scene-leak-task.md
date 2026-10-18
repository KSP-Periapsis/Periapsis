# 345 task — free other bodies' terrain and removed vessels, hub cost, quality presets

Done (2026-10-18): the `tour` harness scenario and its before/after table; terrain of bodies the camera left is freed after 8 s; the hub frees the other vessels and flags, frees a removed craft's nodes and draws the craft only near the pad; ground roughness and specular; terrain and water shader cost cuts (the integer-modulo wrap of the noise lattice, a third of the hub's GPU time); the Low/Medium/High quality preset with the render scale and the machine-based default; camera-forward priority in the terrain scheduler; tests; the stale shadow-distance literal in `SettingsCheck`.

Measured result: at 1920x1200 with no other process on the GPU the hub runs 43 fps by default, 54 fps at Medium, 60 fps at Low (the CPU's 16 ms); the hub after the tour is at 0.98 of the fresh hub's median frame time and 1.03 of its scene nodes.

Not done: batching the space centre's buildings (the hub's CPU limit at Low); the 3.4 GB baseline memory of a fresh hub is not examined.

Files: `data/Geometry/TerrainChunkScheduler.cs`, `data/Settings/GraphicsQualityRules.cs` (new), `data/Settings/GodotGraphicsSettings.cs`; `godot/Scripts/BodyNodes.cs`, `TerrainNodes.cs`, `TerrainShader.cs`, `WaterShader.cs`, `AtmosphereNodes.cs`, `OtherVesselNodes.cs`, `FlagNodes.cs`, `VesselNodes.cs`, `Boot.cs`, `Boot.Tour.cs` (new), `Hub/Boot.Hub.cs`, `Hub/SettingsCheck.cs`, `Boot/BootFlow.cs`, `Settings/DisplayApplier.cs`, `Ui/SettingsGraphicsPage.cs`, `Tracking/TourCheck.cs` (new); tests `TerrainChunkSchedulerTests`, `GraphicsQualityRulesTests` (new); `godot/README.md`.
