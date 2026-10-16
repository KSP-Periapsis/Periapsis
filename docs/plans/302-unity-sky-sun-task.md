# 302 task - Unity sun light and sky

Read `docs/plans/302-unity-sky-sun.md`, `AGENTS.md`. Branch `302-unity-sky-sun`.

1. `sim/Presentation/SunLightRules.cs`, `AtmosphereRules.SkyColour`, `tests/Periapsis.Sim.Tests/SunLightRulesTests.cs`.
2. `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`: `TrySnapshotSunDirection` before the inertial rebuild.
3. Known-bugs entry updated. With the MCP up: measure the light's elevation and `CaptureSky` at 15 m and 40 km.
