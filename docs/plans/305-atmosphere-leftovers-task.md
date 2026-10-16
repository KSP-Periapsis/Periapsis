# 305 task - Atmosphere leftovers

Read `docs/plans/305-atmosphere-leftovers.md`, `AGENTS.md`. Branch `305-atmosphere-leftovers`.

1. `sim/Presentation/AtmosphereRules.cs` (`Absorption`, `OzoneAbsorptionGreen`, `StarFadeStrength`), `sim/Bodies/BodyAtmosphereVisual.cs` (green 0.59, `MinDensityScale` 0.15), `sim/Presentation/SunLightRules.cs` (`SunDiscPosition`).
2. Godot: `AtmosphereShaders.cs` (`absorption_g`), `AtmosphereNodes.cs`. Unity: `AtmosphereScatter.cginc`, `Atmosphere.shader`, `BodyLOD.shader`, `AtmosphereShell.cs`, `BodyRenderer.cs`.
3. `tests/Periapsis.Sim.Tests/AtmosphereRules305Tests.cs`; `AtmosphereRules283Tests` hand values follow the new constants.
4. Known-bugs entry replaced by what is not seen yet; `docs/16` wavelength note.
5. With the Unity MCP on this checkout: `CaptureSky` at noon and 4 degrees, the thin-air body's limb, the disc against its glow.
