# 006 — Body Elevation Maps

## Goal

Load the stored per-body elevation maps specified in docs/14 §7.13 and use them for two consumers, not
one: visible surface relief on celestial bodies instead of perfectly smooth spheres, **and** a
body-fixed-frame elevation query that `sim/` can call. This is a rocket simulation game — no craft/flight
code exists yet, but radar altitude, touchdown detection and landed-vessel support all need "ground
elevation under this lat/lon" as sim-layer data, and a GPU texture bound to a renderer cannot serve that.
Because `sim/` already has a `ProjectReference` on `data/` (`sim/Periapsis.Sim.csproj`), the reader and the
point-sampling API belong in `Periapsis.Data`, engine-agnostic, from the start — not as a Unity-only
texture path that gets a second implementation bolted on later when vessels exist.

The first milestone stays inside the envelope plan 005 already established for the *rendering* half: a new
reader in `Periapsis.Data`, a new texture bound on the existing `BodyLOD` material, visible relief on the
body already being drawn. The sim-facing sampling API rides on the same reader and ships alongside it,
even though nothing in `sim/` consumes it yet — see §5 below and the file-changes section. Close-range
quadsphere LOD, biome blending and scatter objects are named here so their cost is visible, and are
explicitly **not** part of this plan's first milestone.

## Problem

Bodies render as Unity primitive spheres with a diffuse texture (plan 005 added the shipped scaled-space
normal map on top). The silhouette is a perfect circle at every zoom level and the surface has no
geometric variation whatsoever. Zooming past the current `Close` tier makes this worse, not better:
the body just gets bigger and stays smooth.

Until recently this was believed to be unavoidable. It is not — the data exists.

### What doc 14 §7.13 established, and what it overturned

docs/10 §1.3 and ADR-013 were both written on the premise that **no stored heightmap exists anywhere in
the reference install**. That premise has been withdrawn. Read docs/10 §1.3's *second* correction before
anything else in this plan: the earlier negative results were each individually correct but were all
`Texture2D`-shaped searches, and the elevation maps are not `Texture2D`s. They are game-authored
`ScriptableObject`-backed `MonoBehaviour`s (`m_GameObject` null) holding a raw length-prefixed byte array.

The container is fully specified and corpus-validated at **25 of 25 instances, zero anomalies**, on four
independent checks (docs/14 §7.13.1). Layout, offsets relative to `customDataStart`:

```
+0    int32    formatVersion       -- 1 in all 25 instances
+4    string   name                -- aligned string; independent of the object's own m_Name
+N    int32    width
+N+4  int32    height
+N+8  int32    bytesPerTexel       -- 1, 2, 3 or 4
+N+12 int32    payloadLength       -- == width * height * bytesPerTexel
+N+16 byte[]   payload             -- row-major, interleaved, no per-row padding
      int32    rowStride           -- == width * bytesPerTexel
```

Two `scriptId`s carry it with byte-identical layout: `FD9AD6035374F36306EC62B361F751F2` (24 instances)
and `9FFCA02B0AE31BF00763F01F8E7D5B48` (1 instance).

### The body→map binding

docs/14 §7.14.5 decodes `_Height` (`scriptId BFD85A1B14BA642AC8849254D32466AF`), 11 instances, 60 bytes
each, consumed exactly:

```
+0    header (docs/14 §7.14.1)   -- sphere PPtr, flags, enabled, order
+24   int32     0
+28   PPtr      -> a §7.13 map asset. Resolves on 11 of 11.
+40   double    A
+48   double    B
+56   int32     0
```

Per-instance table (docs/14 §7.14.5; body ids added here, from `StockBodyConfigGenerator.BodyIdByName`
as used by `BodyRenderer.BodyTextureNames`):

| Body id | Body | Map asset (`m_Name`) | Dimensions | bpp | `A` | `B` |
|---|---|---|---|---|---|---|
| 5 | Kerbin | `kerbin_height_new` | 4096 × 2048 | 1 | 5000 | −1500 |
| 3 | Eve | `eve_height_new` | 4096 × 2048 | 1 | 5000 | −1500 |
| 8 | Duna | `desertplanet_height` | 4096 × 2048 | 1 | 6000 | 0 |
| 12 | Laythe | `oceanmoon_height` | 4096 × 2048 | 1 | 8000 | −2000 |
| 6 | Mun | `munHeightMap2` | 4096 × 2048 | 1 | 7500 | 0 |
| 2 | Moho | `moho_height` | 2048 × 1024 | 1 | 5000 | 0 |
| 14 | Tylo | `rockymoon_height` | 2048 × 1024 | 1 | 6000 | 0 |
| 10 | Dres | `dwarfplanet1_height` | 2048 × 1024 | 1 | 4000 | 0 |
| 17 | Eeloo | `snowydwarfplanet_height` | 2048 × 1024 | 1 | 4100 | −300 |
| 13 | Vall | `icemoon_mountains` | 1024 × 512 | 1 | 2000 | 0 |
| 13 | Vall | `genericoffset` | 256 × 128 | 1 | 1000 | 0 |

**Ten bodies, eleven instances.** Vall stacks two maps at two resolutions with two different `A` values,
which is the structural proof that elevation is a *sum over instances*, not a single lookup. No `_Height`
instance exists for Gilly (4), Minmus (7), Ike (9), Bop (15), Pol (16); Jool (11) is a gas giant and its
absence is correct. Those bodies keep the current smooth sphere.

Two data quirks a loader must survive, both from docs/14 §7.13.2:

- **The asset's inner `name` field and its own `m_Name` are independent and genuinely disagree on 3 of
  25 assets.** Exactly one of the three is in the `_Height` set: Duna's map is `desertplanet_height` by
  `m_Name` and `desertplanet_height2` by inner `name`. Keying on the wrong one silently drops Duna.
  Following the `PPtr` at `+28` sidesteps the choice entirely, which is why the design below does that.
- **Maps are shared between bodies.** Tylo's `_HeightNoise` instance references `oceanmoon_height`,
  Laythe's map (docs/14 §7.14.6). Not a bug to correct; the same house style plan 005 hit with Minmus's
  scaled-space texture.

Note also that the `BFD85A1B…` class owns `GameObject`s named both `_Height` *and* `_HeightNoise`
(docs/14 §7.14.6) — the node name varies, the class and layout do not, and all 11 instances are read
identically.

### What is deliberately not established: the texel→metres rule

docs/14 §8 item 12 is blunt about this, and this plan does not soften it. **How a texel byte becomes
metres of elevation is not extracted data.** `A` and `B` are recorded as stored numbers and their
interpretation is held at `[H]`. The one thing the data does say is a negative: **`A` is not the body's
peak elevation** — Kerbin's `A` is 5,000 while its highest terrain is publicly known to exceed 6,700 m,
so at least one further term exists that the bytes do not reveal.

Combining `A`, `B` and the texel is *algorithm*, and recovering it from the shipped binary would require
reading the compiled loader. That is prohibited (CLAUDE.md, docs/07 ADR-010). §4 below therefore proposes
an **independently designed** interpretation and labels it as such. It is an engineering choice with a
falsification test attached, not a reverse-engineered formula, and nothing downstream may cite it as one.

### What this plan must not attempt

docs/10 §1.3 and ADR-013: reproducing the original terrain system's *actual* behaviour is **foreclosed by
provenance, not by missing data**. Its noise functions, LOD-split thresholds and mod-stacking order are
compiled code with no public specification. The two legitimate options are an independently-designed
quadsphere/LOD scheme (which may consume the newly-found elevation maps), or convergence on *observable*
behaviour through docs/11's channel. This plan takes the first. No section of it proposes matching a
split threshold, a noise function, or a stacking rule.

**The same applies, separately, to shaders, and it's worth stating plainly rather than leaving implicit.**
docs/10 §1.4 and docs/02 §9 extract shader *vocabulary* — which named shader a material references, which
named properties it sets (`_MainTex`, `_BumpMap`, and so on) — because those names are literal bytes in
the corpus. **The shader's own implementation is not extractable in any form**: HLSL/ShaderLab source is
compiled away in the shipped build, so every fragment/vertex program this project ships, including
`BodyLOD.shader` below and every future one, is original creative work written against the extracted
*vocabulary* (which properties exist, roughly what they're for), never against extracted or decompiled
shader code. The gradient-normal composition, the displacement math, and any detail-noise layer proposed
below are ours to design because there is no clean-room alternative — the same reasoning §"texel→metres"
above applies to data, applies here to code.

## Solution: read the map asset, treat elevation as an independent shading and displacement input

Four pieces, in dependency order.

### 1. A map-asset reader in `Periapsis.Data`

There is currently no reader for the §7.13 format anywhere in `data/Scene/`. `BodyTextureCatalog` only
enumerates `classId 28` (`Texture2D`), which by construction cannot see these objects.

The new reader follows the shape `OrbitReader` already established: enumerate `classId 114`, filter by
`scriptId`, reuse `CelestialBodyReader.ParseMonoBehaviourBase` for `customDataStart`, then read
fixed-offset fields. Both map `scriptId`s share one layout, so one parse path serves both.

```csharp
// data/Scene/SceneMapAsset.cs
public sealed class SceneMapAsset
{
    public string Name { get; init; } = "";      // the inner `name` field (docs/14 §7.13.1)
    public string ObjectName { get; init; } = ""; // m_Name — differs on 3 of 25 assets
    public int Width { get; init; }
    public int Height { get; init; }
    public int BytesPerTexel { get; init; }      // 1, 2, 3 or 4
    public byte[] Payload { get; init; } = System.Array.Empty<byte>();

    /// <summary>
    /// Parse and validate. Returns null when any of the four docs/14 §7.13.1 identities fails —
    /// payloadLength == w*h*bpp, the trailing int32 == w*bpp, exact object consumption,
    /// formatVersion == 1. All four hold on 25 of 25 corpus instances, so a failure means
    /// a misparse, not a tolerable variant. Do not relax these.
    /// </summary>
    public static SceneMapAsset? Parse(byte[] data, long customDataStart, long objEnd, string objectName);
}
```

The four identities are the reader's own acceptance test and should be asserted, not merely checked —
they are what makes a wrong `customDataStart` fail loudly instead of returning plausible garbage.

### 2. A catalogue that resolves the `_Height` binding by reference, not by name

```csharp
// data/Scene/BodyHeightMapCatalog.cs
public sealed class BodyHeightMapCatalog
{
    public static readonly byte[] HeightComponentScriptId =
        CelestialBodyReader.ParseHex("BFD85A1B14BA642AC8849254D32466AF");
    public static readonly byte[] MapAssetScriptIdA =
        CelestialBodyReader.ParseHex("FD9AD6035374F36306EC62B361F751F2");
    public static readonly byte[] MapAssetScriptIdB =
        CelestialBodyReader.ParseHex("9FFCA02B0AE31BF00763F01F8E7D5B48");

    /// <summary>One decoded _Height binding: the map plus the instance's stored A and B.</summary>
    public sealed record HeightBinding(SceneMapAsset Map, double A, double B);

    /// <summary>All 11 bindings found, keyed by the map's inner name.</summary>
    public IReadOnlyDictionary<string, HeightBinding> ByMapName { get; }

    public static BodyHeightMapCatalog Build(SerializedFile sf);
}
```

The `+28` `PPtr` (`int32 m_FileID`, `int64 m_PathID`) is followed to the map object, which sidesteps the
inner-name/`m_Name` divergence entirely. Only `m_FileID == 0` needs handling — the externals table is
undecoded (docs/14 §8 item 8), and if any `_Height` instance turns out to reference across files this
should be reported, not silently skipped. Expected result is **11 bindings of 11**; anything less is a
regression and the reader should log the shortfall with its denominator.

**Body attribution is the one piece the reader cannot do yet.** docs/14 §7.14.5 resolves each instance to
its body by walking `Transform.m_Father` (docs/14 §7.9); `data/Scene/` has no `Transform` reader. Two
options, and this plan takes the cheap one first:

- **Milestone 1** — a static `bodyId → map inner name` table in the Unity layer, exactly parallel to the
  existing `BodyRenderer.BodyTextureNames`. It is small, it is derived from a published corpus-validated
  table, and it is honest about being a hardcoded mapping.
- **Milestone 2** — implement the `Transform` hierarchy walk in `data/Scene/` and attribute instances
  structurally. This also unblocks `_HeightNoise`, `_LandClass` and the launch-site decals, none of which
  have a clean published per-body table to copy.

### 3. Upload as a single-channel texture

Every one of the 11 elevation maps is `bytesPerTexel == 1`, so the payload uploads directly as
`TextureFormat.R8` with no decode step — cheaper than any path `BodyTextureLoader` currently takes. The
16-bit launch-site decals (`bpp == 2`, docs/14 §7.14.6) are **not** in scope here; their byte order is
unverified (docs/14 §7.13.2 labels the bpp↔role correlation `[P]`, explicitly not "16-bit big-endian
height") and they only matter once there is a launch site to stand on.

### 4. Elevation interpretation — an independent design choice, not a decoded formula

Adopt, as a clean-room engineering choice:

```
elevation_metres = (texel / 255) * A + B     // for one _Height instance
elevation_metres = Σ over the body's instances   // Vall has two; the sum is structural, see below
```

Rationale, kept separate from evidence:

- Every `A` is a round multiple of 100 in 1,000–8,000 and every `B` is zero or a round negative in
  0…−2,000. Both are dimensionally consistent with metres (docs/14 §7.14.5). That is the extent of the
  support; it does not reach a formula.
- Summing over instances is the one part with structural backing: Vall carries two `_Height` instances
  with different `A` at different resolutions (docs/14 §7.14.5), and a body-scale map plus a smaller
  detail map is only coherent if the contributions combine.

**This formula is known to be incomplete, and the plan says so up front rather than discovering it later.**
Under it, Kerbin's terrain spans −1,500 m to +3,500 m, against a publicly known peak above 6,700 m — the
same arithmetic docs/14 §8 item 12 uses to prove a further term exists. The likeliest candidate is that
the eleven `_Height` instances are only part of the stack: docs/14 §7.10 counted **12 distinct
height-family `scriptId`s** and only this one is decoded, and docs/14 §7.14.6 shows `_HeightNoise`,
`QuadRemoveMap` and the launch-site decals all consuming maps too. That is a hypothesis about where the
missing term lives, offered to direct the next investigation — not a claim.

**A second, independent reason the gap will not fully close, confirmed by the user rather than derived
from bytes:** the original terrain system is known (publicly, as a description of what kind of system it
is — not its algorithm) to add procedural noise on top of a base map at runtime. If that is where part of
the height budget between the stored base map and the publicly-known peak actually lives, then no amount
of further byte decoding recovers it — it is generated code, and reproducing it exactly is exactly what
ADR-013 and §"What this plan must not attempt" above already forecloses. **Both explanations can be true
at once and this plan does not need to pick one**: some of the gap is plausibly an undecoded stored
component (§7.10's other 11 scriptIds), and some is plausibly runtime noise this project will never
extract because it isn't data. Either way the practical consequence is the same — expect this
implementation's terrain to read systematically lower and smoother than the original's, permanently, not
just until the next decoding pass. §4's exaggeration knob and Milestone 2+'s own independently-designed
detail noise (not reconstructed from anything) are the intended compensation, and "matching exactly" is
not a goal any milestone here is trying to reach.

Two consequences for the implementation:

1. Expose the per-body result through a **single tunable exaggeration multiplier**
   (`_HeightScale` on the material, default `1.0`). Milestone 1 is allowed to look right rather than be
   right, provided the knob is visible and the default is the unmodified formula.
2. Settling it is a docs/11 behavioural-observation task (fly to a known coordinate, read the altimeter,
   compare against the texel) or a public-reference calibration, **not** another scan and **not** a
   reading of the loader. Add it to `observations/QUEUE`. Note this can only ever partially converge —
   see the runtime-noise point above — so "calibrate" here means "tune until it looks and reads
   plausibly right", not "reproduce the original's altimeter exactly."

### 5. A shared, engine-agnostic elevation query for `sim/`

Everything above serves rendering. `sim/` needs the same data for a different purpose — "what is ground
elevation at this body-fixed latitude/longitude" as an input to radar altitude and touchdown/landed-state
logic, once craft exist. There is no vessel/flight code yet, so nothing calls this today, but the API
surface should exist now rather than be re-derived once a lander needs it, and it must live where `sim/`
can reach it without a Unity dependency.

```csharp
// data/Scene/BodyElevationSampler.cs
public sealed class BodyElevationSampler
{
    /// <summary>
    /// Nearest-neighbour sample in the body-fixed frame docs/09 defines. Returns false if this
    /// body has no _Height binding (Gilly, Minmus, Ike, Bop, Pol, Jool, the Sun) — callers fall
    /// back to the sphere radius, exactly as an unmodified-radius body does today.
    /// </summary>
    public bool TryGetElevationMetres(int bodyId, double latitudeRadians, double longitudeRadians,
                                       out double elevationMetres);
}
```

Backed by the same `BodyHeightMapCatalog`/`SceneMapAsset` pair §1–§2 build — one reader, two consumers.
Row-major payload indexing needs the same row-order/longitude-origin answer Milestone 1's `_HeightDebug`
mode settles visually (§Implementation order step 3); this sampler should not guess a second, possibly
different, convention. Nearest-neighbour is deliberately the first cut — bilinear can follow once
something actually calls this in anger.

**This subsection ships as part of Milestone 1's file changes** (it's cheap, and the reader/catalogue it
depends on are being written anyway), but wiring it into an actual radar altimeter or landed-state check
is out of scope until vessel/flight simulation exists — tracked as a future enhancement, not a milestone
here.

## Implementation

### Milestone 1 — relief on the existing sphere (contained; the plan-005-shaped piece)

Load the elevation map, bind it to `BodyLOD`, and derive a surface normal from its gradient. **No
geometry change.** Unity's primitive sphere has far too few vertices for displacement to read as anything
but faceting, so the first visible win comes from shading, exactly as plan 005's did.

The shipped scaled-space normal map (plan 005) and the height-derived normal are different things at
different scales, so they compose rather than compete: perturb by the shipped normal first, then apply
the height gradient on top, each with its own strength.

```hlsl
// BodyLOD.shader, ForwardBase — after the existing tangentNormal reconstruction
// Height-derived detail normal. Central differences on the R8 elevation map;
// _HeightMap_TexelSize is supplied automatically by Unity.
float hL = tex2D(_HeightMap, i.uv - float2(_HeightMap_TexelSize.x, 0)).r;
float hR = tex2D(_HeightMap, i.uv + float2(_HeightMap_TexelSize.x, 0)).r;
float hD = tex2D(_HeightMap, i.uv - float2(0, _HeightMap_TexelSize.y)).r;
float hU = tex2D(_HeightMap, i.uv + float2(0, _HeightMap_TexelSize.y)).r;

// _HeightGradientScale folds together the texel->metres factor (_HeightRangeA),
// the body radius, and an artistic exaggeration; set once per body on the CPU.
float3 heightNormal = normalize(float3((hL - hR) * _HeightGradientScale,
                                       (hD - hU) * _HeightGradientScale,
                                       1.0));

// Compose with the shipped normal map, and fade both out as _LodBlend -> 1
// so the flat-colour distant path is untouched.
tangentNormal = normalize(lerp(tangentNormal,
                               normalize(tangentNormal + heightNormal - float3(0,0,1)),
                               normalInfluence));
```

`_HeightMap` defaults to `"black"`, which yields a zero gradient, so every body without an elevation map
(Gilly, Minmus, Ike, Bop, Pol, Jool, Sun) renders bit-identically to today with no branch.

Milestone 1 also ships a **debug albedo mode** (`_HeightDebug`, off by default) that draws the raw
elevation map as greyscale in place of `_MainTex`. This is not decoration — it is the only cheap way to
settle the row-order and longitude-origin question in §Open Questions, and it should be built first, not
last.

### Milestone 2 — a subdivided sphere and real displacement

Replace `GameObject.CreatePrimitive(PrimitiveType.Sphere)` with a generated mesh for bodies that have an
elevation map, and displace its vertices along the surface normal by `elevation_metres * WorldScale.Factor
* _HeightScale`. A single static subdivision level (a cube-mapped quadsphere, roughly 6 × 64² quads, ~25k
verts per body) is enough to make the silhouette non-circular at the `Close` tier and is a fixed,
predictable cost. Still one mesh per body, still no streaming, still no LOD.

This is where the design becomes an *independent* one. The subdivision scheme, the projection from cube
face to sphere, and the UV convention are ours to choose; they are not reconstructions of anything.

### Milestone 3 — quadsphere LOD (large; separate plan)

**Status: implemented by plan 058** (2026-09-28) — cube-sphere quadtree, worker-thread chunk builds, memory
and disk caching, skirts for level cracks. Not done: cross-face balancing (cube-edge cracks) and a
surface-relative camera; both in `known-bugs.md`.

Camera-distance-driven subdivision, per-patch mesh generation off the main thread, patch caching,
crack-free edges between adjacent levels, and a surface-relative camera. This is the real terrain system
and it deserves its own plan and its own ADR-013 resolution. Do not start it inside this one.

### Milestone 4 — land classes, `8KIndex`, scatter (optional, later)

docs/14 §7.13.3 and §7.15. Worth naming so the scale is visible rather than discovered:

- `8KIndex` is **8192 × 4096 × 3 = 100,663,296 bytes**, the largest single data object in the corpus, and
  it exists for the home body only.
- It is classified `[C]` as an index-and-blend map, **not** an image (27 / 159 / 26 distinct values per
  channel; 1,145 distinct tuples across 33.5 M texels).
- How its indices drive the four `KerbinLocalSpaceUltraQuality - N Blend` materials is **shader
  behaviour and is not decoded** (docs/14 §7.14.2 is explicit that four materials against 58 index values
  is not a 4-way correspondence).
- The land-class component's records are read (11 biomes with names and colours, per-biome scatter
  `Material`/`Mesh` references), but **196 bytes inside each land-class record remain undecoded** (docs/14
  §8 item 13).

None of that is a first pass. It is a separate plan, gated on Milestone 3 existing.

### File changes

#### New: `data/Scene/SceneMapAsset.cs`

The §7.13 container reader. Parses `formatVersion`, inner `name`, `width`, `height`, `bytesPerTexel`,
`payloadLength`, payload and the trailing `rowStride`. Enforces all four validation identities. Engine
agnostic, no Unity types — same constraint the rest of `Periapsis.Data` follows.

#### New: `data/Scene/BodyHeightMapCatalog.cs`

Enumerates `classId 114`, matches the `_Height` `scriptId`, reads the shared 24-byte PQS sub-component
header (docs/14 §7.14.1) for `enabled`, then the `+28` `PPtr` and the `A`/`B` doubles at `+40`/`+48`.
Resolves the `PPtr` to a map object, verifies that object's own `scriptId` is one of the two §7.13 ids,
and parses it via `SceneMapAsset`. Reports the binding count against its denominator (expect 11 of 11).

Reuses `CelestialBodyReader.ParseMonoBehaviourBase` and `CelestialBodyReader.MatchesScript` — both already
`internal` to the assembly, no signature change needed.

**Note the alignment trap.** docs/14 §7.14.4 records `double`s at 4-byte-aligned offsets inside these
components; `_Height`'s `A`/`B` at `+40`/`+48` happen to be 8-aligned relative to `customDataStart`, but
`customDataStart` itself is not 8-aligned in general. Read them with `BitConverter.ToDouble` at a computed
byte offset, never via a struct overlay.

#### New: `unity/Assets/Periapsis/Scripts/BodyHeightMapLoader.cs`

Mirrors `BodyTextureLoader`: a lazily-built catalogue plus a name→`Texture2D` cache, uploading the
`bpp == 1` payload as `TextureFormat.R8` with `LoadRawTextureData` / `Apply(false, true)`. Exposes the
`(A, B)` pair alongside the texture so `BodyRenderer` can compute `_HeightGradientScale`. `wrapMode`
should be `Repeat` in U and `Clamp` in V — an equirectangular map wraps in longitude and does not in
latitude.

#### Modified: `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`

1. Add a `BodyHeightMapNames` table alongside the existing `BodyTextureNames`, keyed by the same body ids,
   from the §7.14.5 table above. Ten entries; Vall carries two names.
2. In `ApplyTextures` (or a sibling `ApplyHeightMap`), look up the body's map, set `_HeightMap`,
   `_HeightRangeA`, `_HeightRangeB` and the derived `_HeightGradientScale`. Bodies with no entry set
   nothing and keep today's behaviour.
3. Nothing in `UpdateBody` changes for Milestone 1 — the existing `_LodBlend` computation already drives
   the fade, and the shader fades height influence with it.
4. Milestone 2 replaces `CreatePrimitive` in `CreateBody` for map-bearing bodies.

#### Modified: `unity/Assets/Periapsis/Shaders/BodyLOD.shader`

New properties `_HeightMap` (2D, default `"black"`), `_HeightGradientScale` (float, default 0),
`_HeightDebug` (toggle). Gradient sampling and normal composition in the `ForwardBase` fragment, and the
same in `ForwardAdd` so extra lights agree. Height influence multiplied by the existing `normalInfluence`
so the distant flat-colour path is provably untouched.

#### New: `data/Scene/BodyElevationSampler.cs`

The sim-facing point query described in §5. No Unity types, same constraint as the rest of
`Periapsis.Data`. Nothing calls it yet — see Future Enhancements — but it ships now so `sim/` and
`unity/` share one reader instead of acquiring two.

#### Modified: `docs/00-project-plan.md`

§4.1's "Planetary terrain: quadsphere LOD, heightmaps" entry and the Next-actions item 11 residual both
track this work. Update them when milestones land, per CLAUDE.md's working agreements — with the number
and the denominator, not a checkmark alone.

#### Unchanged, for now

`BodyTextureCatalog.cs`, `BodyTextureLoader.cs`, `SceneTexture2D.cs`, `SceneTextureStream.cs`,
`BlockDecoders.cs` — the elevation maps are not `Texture2D`s and share none of that path.
`DisplayScale.cs`, `SolarSystemCamera.cs`, `OrbitLineRenderer.cs`, `MaterialBuilder.cs` — no change.
**`sim/Bodies/BodyRecord.cs` is unchanged by this plan's milestones** — it still carries only
`EquatorialRadius` — but not because elevation is out of scope for `sim/`: it's because no vessel/flight
code exists yet to consume a `BodyElevationSampler` call, so there's nothing to wire it into. The sampler
itself is added now (§5) precisely so that when landing/altitude logic is designed, the data-layer half of
it already exists rather than needing a second reader built at that point.

### Implementation order

1. `SceneMapAsset` + a unit test asserting all four §7.13.1 identities on every map asset the corpus
   yields. Expect 25 of 25 across both `scriptId`s — report the denominator.
2. `BodyHeightMapCatalog`, asserting 11 of 11 `_Height` bindings resolve and that the `A`/`B` values match
   the §7.14.5 table exactly. This is a strong oracle: eleven pairs of known doubles is not something a
   misparse reproduces.
3. `BodyHeightMapLoader` + `_HeightDebug` greyscale mode. Settle row order and longitude origin here,
   before any shading depends on them.
4. `BodyElevationSampler` (§5), reusing the row-order/longitude-origin answer step 3 just settled rather
   than re-deriving it. Nothing calls it yet; a unit test comparing its output at a few coordinates against
   hand-computed values from the raw payload is the acceptance bar for this step.
5. Gradient-derived normals in `BodyLOD`, composed with plan 005's normal map. Tune
   `_HeightGradientScale`.
6. Milestone 2 quadsphere mesh + vertex displacement.

## Verification

### Visual tests

1. **`_HeightDebug` on Kerbin**: the greyscale map's continents align with the coastlines in the shipped
   `KerbinScaledSpace300` diffuse texture. Misalignment means the row order or longitude origin is wrong —
   fix it here, not downstream.
2. **`_HeightDebug` on Mun**: crater basins read as dark discs and align with the diffuse texture's craters.
3. **Kerbin, `Close` tier, terminator crossing the view**: mountain ranges cast visible shading relief along
   the day/night boundary. This is the money shot for Milestone 1.
4. **Duna**: loads at all — the `desertplanet_height` / `desertplanet_height2` name divergence is the one
   trap in this data set, and Duna silently rendering smooth is exactly what tripping it looks like.
5. **Vall**: both maps contribute; the 1024×512 mountains map and the 256×128 `genericoffset` sum. Compare
   against loading only the first.
6. **Tylo**: renders with `oceanmoon_height` (Laythe's map) and looks plausible. Shared maps are expected,
   not a bug (docs/14 §7.14.6).
7. **System tier / `_LodBlend` → 1**: relief fades out with the normal map; flat-colour distant bodies are
   pixel-identical to before this change.
8. **Bodies with no elevation map** (Gilly, Minmus, Ike, Bop, Pol, Jool, Sun): pixel-identical to before.
9. **Milestone 2 only** — Kerbin's silhouette at the `Close` tier is visibly non-circular at high
   `_HeightScale`, and returns to a circle at `_HeightScale = 0`.

### Data tests

- `SceneMapAsset` parses 25 of 25 corpus map assets with all four identities holding.
- `BodyHeightMapCatalog` resolves 11 of 11 `_Height` bindings.
- The eleven `(A, B)` pairs read back exactly equal to the docs/14 §7.14.5 table.
- Every resolved map has `bytesPerTexel == 1` (the `bpp == 2/3/4` assets belong to other consumers).

### Regression tests

- Body diffuse and normal map rendering (plans 004, 005) unchanged.
- `_LodBlend` tier transition unchanged.
- Procedural-texture fallback bodies unchanged.

## Risk / Trade-offs

| Concern | Mitigation |
|---|---|
| **The texel→metres rule is not decoded, and the proposed formula is known to be short.** `elevation = texel/255 * A + B` gives Kerbin a 3,500 m peak against a publicly known >6,700 m (docs/14 §8 item 12). | Ship it as an explicitly independent design choice behind a visible `_HeightScale` knob, defaulting to the unmodified formula. Never cite it as reverse-engineered. Queue a docs/11 behavioural observation to calibrate it. Milestone 1 is shading, where a wrong absolute scale is a tuning error rather than a wrong result. |
| **Fidelity to the original terrain system is a non-goal and cannot become one.** Its noise functions and LOD thresholds are compiled code (docs/10 §1.3, ADR-013). | Every milestone here is an independent design consuming extracted map data. If a future reviewer asks "why doesn't this match", the answer is that matching is foreclosed by provenance, and the plan says so at the top rather than in a footnote. |
| **Memory: ~51 MB of elevation payload if every map is loaded at full resolution** (5 × 4096×2048 + 4 × 2048×1024 + 1024×512 + 256×128 = 50,888,704 bytes), plus the same again as GPU R8 textures. | Load lazily, per body, on first render at the `Close` or `Soi` tier, and evict on focus change. R8 is the cheapest possible upload; no mip chain is needed for gradient sampling. A whole-system load is never required — the camera can only be close to one body. |
| **`8KIndex` alone is 100,663,296 bytes** and belongs to the deferred milestone. | Explicitly Milestone 4. Nothing in Milestones 1–3 touches `_TextureAtlas`. |
| **`BodyTextureCatalog` already pins whole `.assets` files in memory** — it does `File.ReadAllBytes` per file and stores the array on every `TextureEntry`. `sharedassets9.assets` is 552,175,132 bytes (docs/14 §9). A map catalogue built the same way doubles that. | Have `BodyHeightMapCatalog` copy out only the payloads it needs and drop the file buffer, rather than retaining it. Worth noting that the existing texture path has the same problem today; fixing it is out of scope here but should not be made worse. |
| **Row order and longitude origin of the map payload are unverified.** docs/14 §7.13.1 specifies row-major with no padding but says nothing about which row is north, and these are not `Texture2D`s so Unity's own convention does not apply. | Settled visually in step 3 by the `_HeightDebug` mode against the already-working diffuse texture. Cheap, decisive, and done before anything depends on it — the same discipline docs/10 P1 applies to UV orientation. |
| **Only 1 of the 12 height-family component types is decoded** (docs/14 §7.10, §7.14.6). `_HeightNoise` beyond the shared class, `QuadRemoveMap` and the launch-site decals contribute elevation this plan ignores. | Accepted for Milestones 1–2: partial relief is strictly better than none. Recorded as the likeliest home of the missing scale term. Milestone 2's Transform-hierarchy walk is what makes attributing the others tractable. |
| **The Milestone 1 body→map table is hardcoded**, duplicating a published table rather than deriving the binding. | Bounded (ten entries), parallel to the accepted precedent in `BodyRenderer.BodyTextureNames`, and superseded by the Transform walk in Milestone 2. |
| **Unity's primitive sphere is too coarse for displacement.** | Which is why Milestone 1 is shading-only. Displacement waits for a generated mesh in Milestone 2 rather than being attempted on a mesh that cannot carry it. |
| **Gradient sampling costs four extra `tex2D` per fragment**, in both forward passes. | Only on bodies with a map, only while `normalInfluence > 0` (i.e. near `Close` tier), where at most a couple of bodies are on screen. Negligible against the 4096×2048 diffuse and normal maps already sampled. |

## Open questions

These want a decision before or during implementation; they are not blockers for starting step 1. The
first two were open when this plan was first drafted and have since been decided; kept here rather than
deleted so the reasoning stays visible, per the same "corrections in place" discipline the specs use.

1. **Decided: yes, elevation must reach the simulation layer.** This is a rocket simulation game — radar
   altitude, touchdown detection and landed-vessel state are core, not optional, even though no
   vessel/flight code exists yet. Consequence: the reader lives in `Periapsis.Data`, not behind a Unity
   texture, and §5/`BodyElevationSampler.cs` is part of Milestone 1's file changes rather than deferred.
   Actually wiring a sampler call into an altimeter or landing check still waits for vessel/flight
   simulation to exist (Future Enhancements) — that part remains genuinely future work, just not an open
   *design* question.
2. **Decided: ADR-013 is accepted in the "independent, convergent" direction, not the "exact match"
   direction.** The original's noise functions and LOD thresholds are compiled code and off-limits
   regardless of effort (`CLAUDE.md`, docs/07 ADR-010) — this was already the plan's premise — and it's
   now reinforced from a different angle: expect this implementation's terrain to permanently read lower
   and smoother than the original's even after every extractable stored component is decoded, because part
   of the original's relief is added procedurally at runtime and has no byte representation to extract in
   the first place. Milestone 2+'s own independently-designed detail noise (§"What this plan must not
   attempt") is how this plan responds to that, not a promise to close the gap. The same reasoning applies
   to shaders, restated in that section: shader source is not extractable in any form, so `BodyLOD.shader`
   and everything after it is original work against extracted *vocabulary*, never against extracted or
   decompiled *implementation*. Writing this up as a formal ADR-013 revision in docs/07 is still worth
   doing before Milestone 3 starts, so the decision has one home instead of living only in this plan.
3. **Is `A` per instance or effectively per body?** Vall's two instances have different `A`, so the field
   is per instance — but whether a consumer sums the instances, takes a maximum, or something else is not
   in the data. The plan assumes a sum, and says so.

## Future enhancements

1. **Calibrate the elevation scale** by behavioural observation (docs/11) or against public reference peak
   elevations, and record the result — including a negative result if the linear form is refuted. Expect
   only partial convergence; see Open Question 2.
2. **Decode the remaining height-family component types** (docs/14 §7.10 — 11 of 12 undecoded). This is
   spec work in `docs/`, not implementation, and is one plausible source of the missing scale term —
   alongside, not instead of, the runtime-noise explanation in Open Question 2.
3. **Transform hierarchy reader in `data/Scene/`** (docs/14 §7.9), replacing every hardcoded per-body
   table in the Unity layer, not just this plan's.
4. **16-bit launch-site elevation decals** (docs/14 §7.14.6) layered over the global map, once there is a
   launch site. Byte order needs establishing first. **Now plan 014**, together with a local clipmap —
   the 32-sub globe cannot show the decal.
5. **`QuadRemoveMap` and ocean rendering** — docs/14 §7.14.6 reads it `[P]` as "is there land above sea
   level here, omit this ocean quad" for Kerbin, Eve and Laythe. Natural companion to Milestone 3.
6. **Land classes and scatter** (docs/14 §7.15) — biome colours are decoded and per-biome scatter
   `Mesh`/`Material` references resolve, so a simplified biome-coloured surface is reachable well before
   the `8KIndex` blending question is.
7. **Independently-designed detail noise layered on top of the base elevation map** (Milestone 2+, not
   reconstructed from the original's algorithm — see "What this plan must not attempt" and Open Question
   2). Some fractal/multi-octave noise, authored by this project, added to the extracted base map's
   displacement so surface roughness reads as plausible rather than as a smoothed 8-bit map with a linear
   scale — this is expected to matter more than further scale-tuning once Milestone 2's real geometry
   exists to display it on.
8. **Wire `BodyElevationSampler` (§5) into an actual radar altimeter / landed-state check**, once
   vessel/flight simulation exists in `sim/`. The data-layer half ships with Milestone 1; this is the
   consumer, deliberately deferred rather than designed against a vessel model that doesn't exist yet.
