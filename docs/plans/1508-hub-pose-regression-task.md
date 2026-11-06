# Task 1508: hub pose cost, steady window

Measurement and cause are in `1508-hub-pose-regression.md`. Code: `FrameProfiler.RestartWindow` (`sim/Diagnostics/FrameProfiler.cs`), the hub profile window in `Boot.Hub.cs`, `TerrainNodes.Update` (`_drawnVersion`, `_viewStamp`, `_decimationPending`, scopes `terrain.cull`, `terrain.decimation`, `terrain.edge-normals`), `AtmosphereNodes.Update` (one `PixelAngle` a frame), test `FrameProfilerWindowTests`.
Verify: `dotnet build godot/Periapsis.Godot.csproj` (0 warnings), quick tier plus terrain tests, `-harness tour -tour-ab-only zzzz -tour-quality 1 -tour-shadow-distance 5000` with `PERIAPSIS_FRAME_PROF=1` (read the `[hub-prof]` lines in the log).
