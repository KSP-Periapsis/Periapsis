# 356 task: terrain grass colour matches the space-centre grass

Read `docs/plans/356-grass-colour.md`. Context files: `data/Geometry/BiomeSurfaceRules.cs` (Grasslands soil), `data/Geometry/TerrainShadingRules.cs` (`FamilyColour`), `godot/Scripts/TerrainShader.cs`, `godot/Scripts/GroundSplatShader.cs`, `godot/Scripts/LookCheck.cs` (`grasscolour`).

Done (2026-10-19): the `grasscolour` harness scenario; the Grasslands soil and grass family colour; the `-shadow-level` argument; the Plan356 test.

Run: `dotnet test tests/Periapsis.Data.Tests --filter Plan356`; `-harness grasscolour -site runway -craft "<install>/Ships/SPH/Aeris 4A.craft"` (temp `-saves`, `-content-settings`, `-game-settings`); the edge row's terrain and site means must agree to about 0.02 sRGB per channel.

Open: the shadow-cascade line (plan section "Item 2").
