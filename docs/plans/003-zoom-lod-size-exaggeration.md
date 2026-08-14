# 003 — Zoom-LOD Size Exaggeration & Distinct Colors

## Goal

Make planets visible when viewing the solar system at full scale, and moons clearly visible when viewing a planetary system at SOI scale. When zoomed close to a single body, show original geometry with textures. Exaggerated representations use distinct flat colors per body instead of stretched textures.

## Problem

With pure linear scaling (`Factor = 1e-6`), body sizes are physically correct but invisible at distance:

| Body | True display radius | Pixels at 15 000 distance (60° FOV, 1080p) |
|------|--------------------|---------------------------------------------|
| Sun | 69.6 | ~8.6 — barely visible |
| Kerbin | 6.4 | ~0.8 — sub-pixel |
| Mun | 2.0 | ~0.2 — invisible |
| Minmus | 0.6 | ~0.07 — invisible |

The entire system spans ~100 000 display units. At system view, the camera sits 15 000–100 000 units away. Planets are dots; moons don't render at all.

## Design

### Core idea: minimum-screen-size guarantee with proportionality cap

Every body gets a display radius that is the **larger** of its true linear radius and a minimum size derived from camera distance — but **capped** at a maximum multiplier of its true radius. This ensures:

1. **Visibility**: every body occupies at least a minimum fraction of the screen
2. **Proportionality**: bodies that are already large enough stay at true scale
3. **Relative ordering**: small bodies stay smaller than large bodies (proportions between small bodies are preserved because they all hit the same cap)

```
minRadius    = cameraDistance × fraction
maxRadius    = trueRadius × maxMultiplier
displayRadius = clamp(minRadius, trueRadius, maxRadius)
```

### Tier-driven parameters

The `fraction` and `maxMultiplier` values depend on the LOD tier, with smooth interpolation near boundaries:

| Tier | fraction | maxMultiplier | Behaviour |
|------|----------|---------------|-----------|
| Close | 0 | 1 | True scale, textured — original geometry |
| SOI | 0.02 | 80 | Focused body at true scale; moons get up to 80× |
| System | 0.05 | 300 | All bodies enlarged; Sun capped at 300× (preserves planet proportions) |

**Why these values work:**

At System tier, distance = 15 000:
- `minRadius = 750` units
- Kerbin (6.4) → power-law exaggerated to ~1090 (power-law preserves proportionality vs linear clamp)
- Mun (2.0) → exaggerated to ~145 (smaller than Kerbin, preserving ordering)
- Sun (69.6) → exaggerated to ~100 (minimal exaggeration, stays dominant but not absurd)
- Eeloo (3.4) → exaggerated to ~120 — visible as distinct disc

At System tier, distance = 80 000:
- `minRadius = 400` units
- Kerbin → capped at 30× = 192
- Mun → capped at 30× = 60
- Sun → 400 (5.7×) — compressed relative to true 10.9:1 ratio, but still largest
- Kerbin:Mun ratio = 192:60 = 3.2:1 — **true proportion preserved**

### Smooth tier transitions

Rather than snapping at tier boundaries, interpolate `fraction` and `maxMultiplier` over a 20% dead zone around each boundary:

```
// Pseudocode
if (tier == Close)
    fraction = 0; maxMult = 1;
else if (tier == Soi)
    fraction = lerp(0, 0.002, blendSoiToSystem); maxMult = lerp(1, 8, blendSoiToSystem);
else // System
    fraction = 0.005; maxMult = 30;
```

The `blendSoiToSystem` value is 0 at the SOI threshold and 1 at the System threshold, computed from camera distance. This prevents visible popping when crossing tier boundaries.

### Focused body exemption at SOI

When at SOI tier, the focused body stays at true scale (`displayRadius = trueRadius`). Only its moons and other bodies in the SOI get exaggerated. This matches the user expectation: "when zoomed into a single object it should show original geometry."

At System tier, all bodies (including the focused one) get the minimum-size guarantee — the focused body is already at true scale since it's close, but at system distance it needs exaggeration too.

### Color scheme

When bodies are exaggerated beyond ~2× their true size, textures look stretched and wrong. The renderer switches to flat colors:

- Each body gets a **distinct, well-separated hue** from a curated palette
- Colors are assigned per bodyId — deterministic, not random
- The transition from textured → flat color is gradual: as `displayRadius / trueRadius` increases from 1.0 to 2.0, the material blends from textured to flat

**Body color palette** (Hue-spread for maximum distinctness):

| Body | Color | Rationale |
|------|-------|-----------|
| Sun | `#FFD966` warm yellow | Already yellow emissive — keep consistent |
| Moho | `#8C7858` dark tan | Scorched rocky world |
| Eve | `#B060D0` purple | The veiled world |
| Gilly | `#A08070` grey-brown | Small captured rock |
| Kerbin | `#4488CC` blue-green | The home body — oceans |
| Mun | `#B0B0B0` light grey | Airless rocky moon |
| Minmus | `#E0E8F0` ice white | Icy minor moon |
| Duna | `#CC6644` rust red | The red planet |
| Ike | `#907060` dark brown | Rocky moon |
| Dres | `#A0A090` olive grey | Belt world |
| Jool | `#88AA44` olive green | Gas giant |
| Laythe | `#5588BB` ocean blue | Ocean moon |
| Vall | `#C8D8E8` ice blue | Ice moon |
| Tylo | `#C0A888` tan | Great moon |
| Bop | `#706050` dark grey | Tumbling moon |
| Pol | `#D0C8A0` pale yellow | Polar moon |
| Eeloo | `#D8D0C0` pale cream | The far world |

### Shader: BodyLOD

A custom shader that blends between textured and flat-colored rendering:

**Properties:**
- `_MainTex` — body texture (same as current)
- `_FlatColor` — distinct color for this body
- `_LodBlend` — 0 = fully textured, 1 = fully flat color
- `_SunDirection` — world-space light direction (for diffuse shading in flat mode)

**Behaviour:**
- `_LodBlend = 0`: Standard diffuse textured rendering (current look)
- `_LodBlend = 1`: Flat color with Lambert diffuse + subtle rim light for depth perception
- In-between: cross-fade between the two

The rim light in flat mode is important — without texture detail, a sphere looks like a flat circle. A Fresnel rim adds edge definition:

```hlsl
// Flat mode fragment
float ndotl = saturate(dot(normal, lightDir));
float rim = pow(1.0 - ndotv, 3.0) * 0.4;
float3 color = _FlatColor.rgb * (ndotl * 0.7 + 0.3) + _FlatColor.rgb * rim;
```

The `0.3` ambient term ensures the dark side isn't pure black.

## File Changes

### New: `unity/Assets/Periapsis/Shaders/BodyLOD.shader`

Custom shader with `_LodBlend` texturing → flat-color cross-fade. Unlit or simple Lambert. Properties: `_MainTex`, `_FlatColor`, `_LodBlend`, `_SunDirection`.

### Modified: `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`

1. **Add `ComputeExaggeratedRadius` method:**
   ```csharp
   public static float ComputeExaggeratedRadius(
       float trueDisplayRadius, float cameraDistance,
       float fraction, float maxMultiplier)
   {
       var minRadius = cameraDistance * fraction;
       var maxRadius = trueDisplayRadius * maxMultiplier;
       return Mathf.Clamp(minRadius, trueDisplayRadius, maxRadius);
   }
   ```

2. **Add tier-parameter table** (Inspector-tunable):
   ```csharp
   [Header("Size Exaggeration")]
   public float systemFraction = 0.005f;
   public float systemMaxMultiplier = 30f;
   public float soiFraction = 0.002f;
   public float soiMaxMultiplier = 8f;
   ```

3. **Modify `UpdateBody`:**
   - Compute `fraction` and `maxMultiplier` from current tier (with smooth blend)
   - Compute `exaggeratedRadius = ComputeExaggeratedRadius(trueDisplayRadius, cameraDistance, fraction, maxMultiplier)`
   - Use `exaggeratedRadius` for `localScale` instead of `trueDisplayRadius`
   - Compute `lodBlend = inverseLerp(trueDisplayRadius, exaggeratedRadius, trueDisplayRadius * 2.0)` — i.e., blend starts at 1× and completes at 2× exaggeration
   - Set `material.SetFloat("_LodBlend", lodBlend)`
   - Set `material.SetColor("_FlatColor", GetBodyColor(body.Id))`

4. **Add `GetBodyColor(int bodyId)` method:**
   - Returns the distinct color from the palette table above
   - Static dictionary keyed by bodyId

5. **Add smooth blend computation:**
   - Near the close/SOI boundary: interpolate fraction from 0 → soiFraction over 20% of the threshold range
   - Near the SOI/System boundary: interpolate from soi values → system values over 20% of the threshold range

### Modified: `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` — `CreateBody`

- Switch material to use `BodyLOD` shader instead of `Standard` / `Unlit/Color`
- Set initial `_FlatColor` from the body color palette
- Set `_LodBlend = 0` (starts textured at close range)

### Modified: `unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs`

- No changes needed for orbit lines — they already scale with `SimToDisplay` and remain visible as lines regardless of body size
- Orbit line width could optionally scale with tier for visibility, but this is low priority

### Unchanged

- `DisplayScale.cs` — no changes. Position pipeline stays pure linear.
- `SolarSystemCamera.cs` — no changes. Distance/zoom mechanics unchanged.
- `WorldScale.Factor` — stays at `1e-6f`. Exaggeration is a rendering-layer concern, not a scale concern.

## Implementation Order

1. **Create `BodyLOD.shader`** — the blend between textured and flat-color. Test in isolation with a test sphere.
2. **Add body color palette** to `BodyRenderer` — static dictionary mapping bodyId → Color.
3. **Switch `CreateBody` to use BodyLOD shader** — set `_FlatColor` per body, `_LodBlend = 0`.
4. **Add `ComputeExaggeratedRadius`** — pure function, unit-testable.
5. **Add tier-parameter fields** to `BodyRenderer` (Inspector-tunable).
6. **Wire up `UpdateBody`** — compute exaggerated radius, set `_LodBlend` based on exaggeration ratio.
7. **Add smooth tier transitions** — interpolate parameters near boundaries.
8. **Visual testing** — tune `systemFraction`, `systemMaxMultiplier`, `soiFraction`, `soiMaxMultiplier` iteratively.

## Verification

### Unit tests

```csharp
[Fact]
void ComputeExaggeratedRadius_closeRange_returnsTrueRadius()
{
    // At close range, minRadius < trueRadius → no exaggeration
    var result = ComputeExaggeratedRadius(6.4f, 20f, 0.005f, 30f);
    result.Should().Be(6.4f);
}

[Fact]
void ComputeExaggeratedRadius_systemRange_enlarges()
{
    // At system range, minRadius > trueRadius → exaggerated
    var result = ComputeExaggeratedRadius(6.4f, 15000f, 0.005f, 30f);
    result.Should().Be(75f); // 15000 * 0.005 = 75
}

[Fact]
void ComputeExaggeratedRadius_respectsMaxMultiplier()
{
    // Very small body at extreme distance — capped
    var result = ComputeExaggeratedRadius(0.6f, 100000f, 0.005f, 30f);
    result.Should().Be(18f); // 0.6 * 30 = 18, not 500
}

[Fact]
void ComputeExaggeratedRadius_proportionsPreservedAmongCapped()
{
    // Two small bodies both hitting the cap → ratio preserved
    var kerbin = ComputeExaggeratedRadius(6.4f, 80000f, 0.005f, 30f);
    var mun = ComputeExaggeratedRadius(2.0f, 80000f, 0.005f, 30f);
    // Both capped: 6.4*30=192, 2.0*30=60
    (kerbin / mun).Should().BeApproximately(6.4f / 2.0f, 0.01f);
}
```

### Visual tests

1. **System view**: all planets visible as colored discs, Sun clearly largest, outer planets visible
2. **SOI view (Kerbin focused)**: Kerbin at true scale with texture, Mun and Minmus enlarged and colored
3. **Close view**: Kerbin at true scale with texture, no exaggeration visible
4. **Smooth transitions**: no popping when crossing tier boundaries — gradual size/color change
5. **Color distinctness**: every body has a recognizable, unique color — no two adjacent bodies share a hue
6. **Proportionality check**: at System view, Kerbin disc is visibly larger than Mun disc (not equal)
7. **Sun proportionality**: Sun is still the largest object at System view, but not so large it blocks inner planets

## Risk / Trade-offs

| Concern | Mitigation |
|---------|-----------|
| Exaggerated bodies overlap at system view | The `maxMultiplier` cap prevents any single body from growing unbounded. At extreme distances, all bodies converge to their capped size — but the cap preserves relative ordering. |
| Flat colors look "gamey" compared to textured close-up | The smooth `_LodBlend` transition means the texture is fully visible at close range. The flat color only kicks in when the body is too small for texture detail to resolve. |
| Tuning `fraction` and `maxMultiplier` is subjective | Inspector-tunable fields with sensible defaults. The unit tests verify the math; visual tuning is iterative. |
| Shader adds a material switch | Only one shader needed — `BodyLOD` replaces both `Standard` and `Unlit/Color`. Simpler material management overall. |
| Moons at system view may still be small even with 30× | Minmus at 30× = 18 units radius — visible but small. If needed, moons can have a separate (higher) maxMultiplier. Future enhancement. |
| Performance: extra shader passes | BodyLOD is simpler than Standard shader (no specular, no normal maps). Net performance improvement at distance. |
