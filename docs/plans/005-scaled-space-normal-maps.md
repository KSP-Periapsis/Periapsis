# 005 — Scaled-Space Normal Maps

## Goal

Add normal map rendering to celestial bodies so surface detail is visible under directional sunlight. Each body's second scaled-space texture (identified in docs/14 §7.12 as a normal map) should be loaded alongside the existing diffuse texture and applied via the BodyLOD shader.

## Problem

Bodies currently render with diffuse textures only. Under the directional sun light (plan 004), the surface looks flat — there is no per-pixel surface variation from normal mapping. The reference install ships a normal map for every body (14 of 16, plus 2 confirmed by name) but the loader and renderer ignore them entirely.

### What doc 14 §7.12 establishes

Each non-Sun body has a scaled-space `GameObject` at `m_Layer == 10` carrying a `MeshRenderer` whose `Material` references **two** textures: a diffuse (first) and a normal map (second). The second texture is confirmed as a normal map by:

- **Literal name**: Jool's is `CloudPattern_NRM`, Minmus's is `NormalMap`
- **Packed-channel DXT5 signature**: Red channel pinned at 255 while green/blue/alpha vary independently — checked for 8 of 11 DXT5-format second textures, zero exceptions
- **Inconclusive for 3 BC7 bodies** (Eeloo, Moho, Eve) — the `dxtpeek` tool does not decode BC7 blocks, but the pattern from the other 10 is strong

### Normal map inventory (from §7.12 table)

| Body ID | Body | Diffuse (1st) | Normal map (2nd) | Format | Notes |
|---------|------|---------------|-------------------|--------|-------|
| 2 | Moho | `moho01` | `moho02` | BC7 | |
| 3 | Eve | `Eve2_00` | `Eve2_01` | BC7 | |
| 4 | Gilly | `evemoon100` | `evemoon101` | DXT5 | |
| 5 | Kerbin | `KerbinScaledSpace300` | `KerbinScaledSpace301` | — | External material ref (§7.12) |
| 6 | Mun | *(external)* | *(external)* | — | External material ref (§7.12) |
| 7 | Minmus | `NewMunSurfaceMap00` | `NormalMap` | DXT5 | Anomalous naming (uses Mun's texture) |
| 8 | Duna | `Duna [Albedo]` | `Duna5_01` | DXT5 | |
| 9 | Ike | `desertplanetmoon00` | *(missing)* | — | Only one texture resolved (§7.12) |
| 10 | Dres | `dwarfplanet100` | `dwarfplanet101` | DXT5 | |
| 11 | Jool | `CloudPattern_low` | `CloudPattern_NRM` | DXT5 | Confirmed by name |
| 12 | Laythe | `newoceanmoon00` | `newoceanmoon01` | DXT5 | |
| 13 | Vall | `gp1icemoon00` | `gp1icemoon01` | DXT5 | |
| 14 | Tylo | `rockyMoon00` | `rockyMoon01` | DXT5 | |
| 15 | Bop | `gp1minormoon100` | `gp1minormoon101` | DXT5 | |
| 16 | Pol | `gp1minormoon200` | `gp1minormoon201` | DXT5 | |
| 17 | Eeloo | `snowydwarfplanet00` | `snowydwarfplanet01` | BC7 | |

**Summary**: 13 bodies have both diffuse + normal resolvable by name. Kerbin/Mun have external material refs (not yet resolvable — §7.12/§8 item 8). Ike has no second texture. Three bodies (Moho, Eve, Eeloo) use BC7 format for the normal map — already software-decoded to RGBA32 by `BlockDecoders.DecodeBC7`.

### DXT5 normal map format

The DXT5-encoded normal maps use a packed-channel convention: R pinned at 255, G and A carry independent data. This is a common "store Y in G, Z in A, reconstruct X" trick. Unity can consume DXT5 data directly via `LoadRawTextureData` (already implemented in `BodyTextureLoader.CreateUnityTexture`). The shader must know to reconstruct the normal from the packed channels.

However, a simpler approach is available: Unity's built-in `UnpackNormal` expects a DXT5nm-format texture (R=0, G=Y, B=0, A=X, with Z reconstructed). The shipped textures use a different packing (R=255, G and A vary). Two options:

1. **Software-repack to DXT5nm**: Decode the DXT5 blocks, rearrange channels, re-encode. Complex.
2. **Custom shader sampling**: Sample the texture as a plain RGBA texture and reconstruct the normal in the shader. Simpler, and we already have a custom shader (BodyLOD).

**Option 2 is the right choice.** The BodyLOD shader already exists (referenced in code, needs to be created as a file). It can sample the normal map texture directly and reconstruct the normal vector from whichever channel packing the shipped textures use.

## Solution

### 1. Add normal map names to the body texture mapping

Extend `BodyRenderer.BodyTextureNames` to a struct or parallel dictionary that carries both diffuse and normal map candidates:

```csharp
private static readonly Dictionary<int, (string[] diffuse, string[] normal)> BodyTextureNames = new()
{
    { 2, (new[] { "moho01" },          new[] { "moho02" }) },
    { 3, (new[] { "Eve2_00" },         new[] { "Eve2_01" }) },
    { 4, (new[] { "evemoon100" },      new[] { "evemoon101" }) },
    { 5, (new[] { "KerbinScaledSpace300" }, new[] { "KerbinScaledSpace301" }) },
    { 6, (new[] { "NewMunSurfaceMapDiffuse" }, new[] { "NewMunSurfaceMapNormals" }) }, // candidate — unconfirmed
    { 7, (new[] { "NewMunSurfaceMap00" }, new[] { "NormalMap" }) },
    { 8, (new[] { "Duna [Albedo]" },   new[] { "Duna5_01" }) },
    // Ike (9): no normal map available
    { 10, (new[] { "dwarfplanet100" }, new[] { "dwarfplanet101" }) },
    { 11, (new[] { "CloudPattern_low" }, new[] { "CloudPattern_NRM" }) },
    { 12, (new[] { "newoceanmoon00" }, new[] { "newoceanmoon01" }) },
    { 13, (new[] { "gp1icemoon00" },   new[] { "gp1icemoon01" }) },
    { 14, (new[] { "rockyMoon00" },    new[] { "rockyMoon01" }) },
    { 15, (new[] { "gp1minormoon100" }, new[] { "gp1minormoon101" }) },
    { 16, (new[] { "gp1minormoon200" }, new[] { "gp1minormoon201" }) },
    { 17, (new[] { "snowydwarfplanet00" }, new[] { "snowydwarfplanet01" }) },
};
```

Bodies without a normal map (Ike, Sun) simply have no normal entry — the shader falls back to a flat geometric normal.

### 2. Load normal maps alongside diffuse textures

Extend `ApplyTexture` (or rename to `ApplyTextures`) to also load and assign the normal map:

```csharp
private void ApplyTextures(Material mat, int bodyId, bool isSun)
{
    if (isSun) { /* existing sun path */ return; }

    if (BodyTextureNames.TryGetValue(bodyId, out var entry))
    {
        // Diffuse
        var diffuse = BodyTextureLoader.TryLoadFirst(entry.diffuse);
        if (diffuse != null)
            mat.SetTexture("_MainTex", diffuse);

        // Normal map
        var normal = BodyTextureLoader.TryLoadFirst(entry.normal);
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
        }
    }
    else
    {
        ApplyProceduralTexture(mat, bodyId, isSun);
    }
}
```

The `BodyTextureLoader.TryLoad` path already handles all relevant formats:
- **DXT5 normal maps**: Uploaded as raw block data via `TextureFormat.DXT5` — Unity consumes directly
- **BC7 normal maps** (Moho, Eve, Eeloo): Software-decoded to RGBA32 by `BlockDecoders.DecodeBC7`, uploaded as `TextureFormat.RGBA32`
- **Missing normal maps** (Ike, Kerbin/Mun external refs): `TryLoadFirst` returns null, shader uses geometric normal

### 3. Modify the existing BodyLOD shader with normal map support

The shader already exists at `unity/Assets/Periapsis/Shaders/BodyLOD.shader` with ForwardBase + ForwardAdd passes, Lambert diffuse, rim lighting, and `_LodBlend` textured↔flat cross-fade. It needs the following additions:

**New property:**
- `_BumpMap` — normal map texture (2D)
- `_NormalStrength` — multiplier for normal map intensity (default 1.0)

**Vertex struct changes (both passes):**
- Add `float4 tangent : TANGENT;` to `appdata` (Unity's built-in sphere has tangents)
- Add `float3x3 _TangentToWorld : TEXCOORD3;` (or equivalent TBN output) to `v2f`
- Compute the TBN matrix in the vertex shader using `UnityObjectToWorldNormal`, `UnityObjectToWorldDir(v.tangent)`, and the cross product for the bitangent

**Fragment shader changes (ForwardBase):**
- When `_BumpMap` is assigned: sample it, reconstruct the tangent-space normal, transform to world space via the TBN matrix, use for lighting instead of the geometric normal
- When `_BumpMap` is not assigned: fall back to geometric normal (current behaviour)
- `_LodBlend` cross-fades between textured (with normal map) and flat colour — normal map influence should fade as `_LodBlend` → 1.0

**Normal map channel reconstruction:**

The DXT5-packed normal maps have R=255, G and A carrying data. In the shader:

```hlsl
// Sample the normal map as RGBA
float4 packedNormal = tex2D(_BumpMap, i.uv);
// Reconstruct normal: the shipped format stores two independent channels
// in G and A, with R pinned at 1.0. Reconstruct the missing channel.
float2 ny_nz = packedNormal.ga * 2.0 - 1.0;  // unpack from [0,1] to [-1,1]
float nx = sqrt(1.0 - dot(ny_nz, ny_nz));      // reconstruct X
float3 tangentNormal = float3(nx, ny_nz.x, ny_nz.y);
tangentNormal = normalize(tangentNormal) * _NormalStrength;
```

**Note:** The exact channel mapping needs visual verification at runtime. If the reconstruction looks inverted or wrong, the channel swizzle (`.ga` vs `.ag` vs `.rg` etc.) will need adjustment. This is a tuning step, not a design risk — the data is confirmed as a packed normal map, only the channel assignment is uncertain until seen on-screen.

**ForwardAdd pass:** Also needs the same normal map treatment for additional lights to look correct.

### 4. Handle the `_LodBlend` transition with normal maps

When `_LodBlend` approaches 1.0 (flat colour mode), the normal map contribution should fade out — flat colour mode doesn't benefit from normal mapping since the body is too small for the detail to resolve. The shader should multiply normal contribution by `(1.0 - _LodBlend)`:

```hlsl
float normalInfluence = 1.0 - _LodBlend;
float3 finalNormal = lerp(geometryNormal, perturbNormal, normalInfluence);
```

## File Changes

### Modified: `unity/Assets/Periapsis/Shaders/BodyLOD.shader`

Add `_BumpMap` property, tangent input to both vertex structs, TBN matrix computation, and normal map sampling + channel reconstruction in both fragment shaders. Normal influence fades with `_LodBlend`.

### Modified: `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`

1. **Change `BodyTextureNames` type** from `Dictionary<int, string[]>` to `Dictionary<int, (string[] diffuse, string[] normal)>` with normal map names for every body that has one.

2. **Rename `ApplyTexture` → `ApplyTextures`**, add normal map loading path. Set `_BumpMap` on the material and enable `_NORMALMAP` keyword when a normal map is found.

3. **No changes to `UpdateBody`** — the existing `_LodBlend` computation already handles the textured ↔ flat transition. The shader internally fades normal map influence based on `_LodBlend`.

### Modified: `unity/Assets/Periapsis/Scripts/BodyTextureLoader.cs`

No changes needed. The existing `TryLoad` / `TryLoadFirst` / `CreateUnityTexture` pipeline already handles all relevant formats (DXT5, BC7, RGBA32). Normal map textures flow through the same path as diffuse textures.

### Unchanged

- `BodyTextureCatalog.cs` — no changes. Already indexes all `Texture2D` objects by name.
- `BlockDecoders.cs` — no changes. BC4/BC7 decode already works.
- `DisplayScale.cs`, `SolarSystemCamera.cs`, `OrbitLineRenderer.cs` — no changes.
- `MaterialBuilder.cs` — no changes. This is for `.mu` model parts, not celestial bodies.

## Implementation Order

1. **Add normal map support to `BodyLOD.shader`** — add `_BumpMap` property, tangent input, TBN matrix, normal map sampling with channel reconstruction. Keep existing LOD blend. Test in Unity with a known normal map texture.
2. **Change `BodyTextureNames` to carry normal map names** — add the second texture name for each body.
3. **Update `ApplyTexture` → `ApplyTextures`** — load and assign normal maps alongside diffuse.
4. **Visual verification** — check each body renders with correct surface detail. Tune `_NormalStrength` and channel reconstruction if needed.
5. **Edge case verification** — Ike (no normal map), Kerbin/Mun (external refs, likely no normal map loaded), Sun (unlit, no normal map).

## Verification

### Visual tests

1. **Focus on Duna at SOI range**: Surface shows crater/terrain detail from normal mapping under directional sunlight. Terminator line (day/night boundary) shows surface relief.
2. **Focus on Jool**: Cloud pattern has visible depth from `CloudPattern_NRM`.
3. **Focus on Mun**: Crater detail visible from normal map (if texture loads — external ref may prevent this).
4. **System view**: Bodies are small enough that `_LodBlend` → 1.0, normal maps fade out, flat colours dominate. No artefacts from normal mapping at distance.
5. **Close view**: Full texture + normal map detail. Surface relief visible at grazing angles.
6. **Ike**: Renders correctly without a normal map — geometric normal only, same as current behaviour.
7. **Moho/Eve/Eeloo**: BC7-decoded normal maps render correctly (software-decoded to RGBA32, then sampled in shader).

### Regression tests

- Bodies without normal maps (Sun, Ike) render identically to current behaviour.
- `_LodBlend` transition still works — flat colour mode at distance, textured at close range.
- Existing diffuse-only bodies (fallback procedural textures) unaffected.

## Risk / Trade-offs

| Concern | Mitigation |
|---------|-----------|
| Channel packing may differ from assumed `.ga` reconstruction | Visual verification will catch this immediately. The shader's channel swizzle is a one-line change. The 8-body DXT5 sample showed R=255 pinned — the data is definitely a packed normal map, only the channel assignment needs visual confirmation. |
| Kerbin/Mun normal maps not loadable (external material refs) | These bodies already have their diffuse textures loaded by name from `sharedassets2.assets`. If the normal map texture names are correct (`KerbinScaledSpace301`), they should load through the same catalog path. If not, they gracefully fall back to geometric normals. |
| BC7 normal maps (Moho, Eve, Eeloo) lose precision in software decode | BC7 decode to RGBA32 is already implemented and working for diffuse BC7 textures. Same precision applies to normal maps — sufficient for visual quality. |
| Normal maps add texture memory | Each normal map is the same resolution as its diffuse counterpart (2048×1024 to 8192×4096). Total additional memory is roughly doubling the texture footprint. Acceptable for a visual quality improvement. |
| Shader complexity increases | BodyLOD is a simple single-pass shader. Adding normal map sampling is one extra `tex2D` and a few ALU operations. Negligible GPU cost compared to the existing Standard shader fallback. |
| Minmus uses Mun's texture (anomalous naming) | Already handled — the loader finds `NormalMap` by name regardless of which body it's "supposed" to belong to. The visual result may or may not look correct for Minmus, but it won't crash. |

## Future Enhancements

1. **Resolve Kerbin/Mun external material refs** — decode `SerializedFile`'s externals table (§8 item 8) to load their scaled-space materials (and thus normal maps) from `sharedassets2.assets`.
2. **Investigate Ike's missing normal map** — §7.12 notes the blind scan may have missed a second texture at a non-standard offset. A targeted scan of Ike's `Material` object could find it.
3. **BC7 normal map verification** — once a BC7 block decoder with per-block endpoint inspection is available, verify the packed-channel signature for Eeloo/Moho/Eve matches the DXT5 pattern.
4. **Per-body `_NormalStrength` tuning** — some bodies may benefit from stronger or weaker normal map intensity. Could be added to the body texture mapping as a per-body multiplier.
5. **PQS terrain normal maps** — §7.7 identifies per-body terrain materials with diffuse/normal pairs per elevation band. These are for close-range surface rendering, not scaled-space — a separate plan for surface-level detail.
