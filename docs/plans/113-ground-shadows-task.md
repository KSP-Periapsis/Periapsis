# 113 task — craft cast shadows on the ground

Read `docs/plans/113-ground-shadows.md`, `AGENTS.md` (C# 9 under `unity/`; never a raw newline inside a string
literal; "A clean console is not a compile check").

Read: `data/Settings/GraphicsSettings.cs` and its tests, `unity/Assets/Periapsis/Scripts/GraphicsSettingsApplier.cs`,
the settings UI that edits graphics (grep `GraphicsSettings` in `unity/Assets/Periapsis/Scripts`), `BodyRenderer.cs`
(`Awake`, `DisablePlanetShadows`), `TerrainQuadtreeRenderer.cs` (~350-375), `unity/Assets/Periapsis/Shaders/BodyLOD.shader`
and `GroundSplat.shader` (whole), the facility build code (grep `shadowCastingMode` / `MeshRenderer` under
`unity/Assets/Periapsis/Scripts/SpaceCenter`).

## Block 1

1. `GraphicsSettings`: `Shadows` (default true) and `ShadowDistanceMetres` (default 600, clamped 50–5000), persisted
   like the other graphics keys (round-trip test next to the existing ones).
2. `GraphicsSettingsApplier`: apply `QualitySettings.shadows` (All / Disable), `shadowDistance`, `shadowCascades = 4`,
   `shadowProjection = StableFit`. Settings UI: a toggle and a distance field/slider in the graphics section, in the
   existing UI kit style.
3. `BodyRenderer`: serialized `sunShadowStrength` (0.8), `sunShadowBias` (0.05), `sunShadowNormalBias` (0.4); in
   `Awake` set the sun light to soft shadows with those values when the setting is on, none when off. Keep
   `DisablePlanetShadows` for the planet spheres.
4. `TerrainQuadtreeRenderer`: terrain chunks cast and receive (water stays off).
5. `BodyLOD.shader`: in the ForwardBase pass add `#pragma multi_compile_fwdbase`, include `AutoLight.cginc`, add shadow
   coordinates to the vertex output (`SHADOW_COORDS` / `TRANSFER_SHADOW`; the v2f must have a `pos` field the macros
   expect, rename if needed), and multiply only the directional light's diffuse term by `SHADOW_ATTENUATION` — not
   ambient, not the flat/planet variant's look (keep the planet path's visuals identical: apply attenuation only in the
   terrain variant, or accept attenuation = 1 there since the spheres neither cast nor receive). Add a shadow-caster
   pass (`UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"` is acceptable if the vertex positions are not displaced in
   the shader; if they are, write a minimal caster pass with the same displacement).
6. `GroundSplat.shader`: the same receiving and a caster pass.
7. Offline compile (scratch csproj `<scratchpad>\unitycheck\unitycheck.csproj`
   after `powershell -File unity/sync-plugins.ps1`); `dotnet test Periapsis.sln` green. Shaders cannot be compiled
   offline; say so and list exactly what changed in each shader.

Do not commit; do not open the Unity Editor.

## Acceptance

- [x] Setting + applier + UI; round-trip test
- [x] Light, terrain chunks, shaders (receive + caster)
- [x] Offline compile 0 errors; `dotnet test` green
- [x] Live captures (reviewer)
