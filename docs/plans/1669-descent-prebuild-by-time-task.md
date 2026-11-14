# Task 1669: terrain prebuild by time to reach

Done by one agent in one branch (see the plan). Files: `data/Geometry/TerrainDisplayRule.cs`, `godot/Scripts/BodyNodes.cs`, `godot/Scripts/TerrainBakeSystem.cs`, `godot/Scripts/Boot.Surface.cs`, `godot/Scripts/Boot.cs`, `godot/Scripts/SurfaceObjectNodes.cs`, `godot/Scripts/Harness/Flight/LandingCheck.cs`, `sim/Diagnostics/FrameProfiler.cs`, `tests/Periapsis.Data.Tests/TerrainPrebuildRuleTests.cs`.

Check: `-harness landing` with `PERIAPSIS_LANDING_DESCENT=1 PERIAPSIS_LANDING_BODY=Moho PERIAPSIS_LANDING_WAIT=15 PERIAPSIS_LANDING_START_KM=90 PERIAPSIS_LANDING_SPEED=300 PERIAPSIS_LANDING_WARP=10 PERIAPSIS_LANDING_SECONDS=35 PERIAPSIS_FRAME_PROF=1 PERIAPSIS_HITCH_MS=50 PERIAPSIS_QUALITY=0`; the log reads "arrays ... (reused)", and `profileHitches` has no `terrain.*` or `site.*` scope.
