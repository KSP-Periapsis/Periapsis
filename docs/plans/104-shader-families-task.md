# 104 task — flares glow, depth masks are invisible, particle materials blend

Read `docs/plans/104-shader-families.md` and `AGENTS.md` (C# 9 under `unity/`; data literals vs trademarks; "A clean
console is not a compile check").

Read: `data/Model/MuMeshExtractor.cs` (`FamilyFromShaderName`, `OldIndexToFamily`), `data/Model/ModelExtract.cs`
(`MaterialFamily`), `unity/Assets/Periapsis/Scripts/MaterialBuilder.cs` (family switch, `ApplyAdditive`,
`ApplyTransparent`), `unity/Assets/Periapsis/Shaders/DebugMarker.shader` and how it is found at runtime (grep
`Periapsis/DebugMarker` and any always-included-shaders setup, e.g. `ProjectSettings/GraphicsSettings.asset` or a
shader-reference asset), and the corpus-walk style in `tests/Periapsis.Data.Tests/RendererPresence101Tests.cs`.

## Block 1 — data

1. `MaterialFamily.DepthMask`.
2. `FamilyFromShaderName`, before the existing checks: exact `DepthMask` → DepthMask; contains `Translucent Additive`
   → Additive; contains `Particles/Alpha Blended` → Transparent. Keep the rest.
3. `ShaderFamilies104Tests.cs` (corpus-guarded): count materials by shader name; assert the plan's three rows (13 / 28 /
   4 and their new families); assert no shader name containing `Additive` maps to a non-Additive family; print the full
   shader → family table.
4. `dotnet test Periapsis.sln` green; report counts and the printed table.

## Block 2 — Unity

1. `Periapsis/DepthMask` shader: one pass, `ColorMask 0`, `ZWrite On`, `ZTest LEqual`, `Cull Back`, queue
   `Geometry-10`. Make sure it is available in a player build the same way the existing Periapsis shaders are.
2. `MaterialBuilder`: DepthMask family creates its material from that shader (no textures, no Standard setup).
3. Offline compile with the scratch csproj
   (`<scratchpad>\unitycheck\unitycheck.csproj`)
   after `powershell -File unity/sync-plugins.ps1`. A new `.shader` needs a `.meta`; generate it the way the repo's
   existing shader metas look (a fresh GUID).

Do not commit; do not open the Unity Editor. Report changes, test counts, the printed table and the compile result.

## Acceptance

- [x] Family mappings + census test; `dotnet test` green
- [x] DepthMask shader + builder; offline compile 0 errors
- [x] Live: no flare quad; no pod depth-mask patch (reviewer)
