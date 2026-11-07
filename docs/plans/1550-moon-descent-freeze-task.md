# Task 1550: moon descent freeze

Done by one agent in one branch (see the plan). Files: `godot/Scripts/BodyNodes.cs`, `godot/Scripts/TerrainShader.cs`, `godot/Scripts/TerrainBakeSystem.cs`.

Check: `-harness landing` with `PERIAPSIS_LANDING_DESCENT=1 PERIAPSIS_FRAME_PROF=1 PERIAPSIS_HITCH_MS=60 PERIAPSIS_QUALITY=0 --max-fps 30`; compare `frameTimeMaxAfterWarmupMs` and `profileHitches` with `PERIAPSIS_TERRAIN_PREBUILD_FACTOR=1` and on origin/main.
