# 354 task - island airfield and placed-scenery materials

Read `docs/plans/354-island-materials.md`, `docs/plans/320-pad-base.md` (the shader decides the alpha cut), `docs/plans/312-godot-decal-zfight.md` and `docs/17-ksc-facility-data.md` section 13 first. Godot head and shared `data/` only (Unity frozen).

Done (2026-10-18): `SceneryMaterialRules`, `ShaderBlendSummary`, `ReadParsedShaders`; the facility builder draws by the rule, applies texture tiling, draws flares and decals as overlays; the terrain shader's share, detail and noise floors; the placedscan modes; the
diagnostic switches; the harness views; tests.

Run:
- `PERIAPSIS_KSP_INSTALL=<install> dotnet test Periapsis.sln` (two `Passed!` lines), `dotnet build godot/Periapsis.Godot.csproj`.
- Tool: `dotnet run --project docs/analysis-tools/placedscan -- <install root> materials [regex] | shaderstates <regex> | shaderdump <name> [depth]`.
- Harness (double-precision engine, temp `-saves`, `-content-settings`, `-game-settings`, `-out`; `PERIAPSIS_HUD=off` for clean pictures): `-harness surface-objects` with `PERIAPSIS_SURFACE_VIEWS=island-tower,island-runway,island-top,island-slope-a`,
  `-harness bodylook -look-body 5 -look-lat -1.6351 -look-lon 161.913 -look-heights 40,200,700 -look-pitches 8,15,30` (`PERIAPSIS_TERRAIN_WEIGHTFIX=0` for the before picture).
- Diagnostics: `PERIAPSIS_FACILITY_TEXDUMP=<folder>`, `PERIAPSIS_SCENERY_HIDE=Multiply,Decal`, `PERIAPSIS_TERRAIN_NANCHECK=1`.

Files: see the plan's table.
