# 400 task - old-format materials on the install's shaders

Read `docs/plans/400-old-format-shaders.md`, `docs/02` §7.2 and §7.2.2, `docs/plans/354-island-materials.md` and `data/Parts/PartMaterialRules.cs` first. Shared `data/` and the Godot head only (Unity frozen).

Done (2026-10-20): `OldFormatShaders`, `MaterialData.ResolvedShaderName`, corrected layouts (11, 12, 13, 15), `PartSurface.Roughness`/`SpecularStrength`, Godot `ModelBuilder` highlight, the `placedscan` modes `shaderprops`, `oldmat`, `oldpairs`, tests, docs.

Run:
- `PERIAPSIS_KSP_INSTALL=<install> dotnet test Periapsis.sln` (two `Passed!` lines), `dotnet build godot/Periapsis.Godot.csproj`.
- Tool: `dotnet run --project docs/analysis-tools/placedscan -- <install root> shaderprops <regex> | oldmat [index|shader] | oldpairs`.
- Harness: `-harness heat -site runway -craft "<install>/Ships/SPH/Aeris 4A.craft"` with temp `-saves`, `-content-settings`, `-game-settings`, `-out`; `PERIAPSIS_PART_SPECULAR=off` for the before picture.
