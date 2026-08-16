# 009-terrain-color-and-water-shader.md — Elevation-coloured ground and a procedural ocean for the home body

## Goal

When the camera closes in on the home body (Kerbin) and its quadsphere terrain mesh swaps in (plan 006
Milestone 2), the ground should read as *terrain* — low ground green/tan, high ground grey-brown, peaks
white — instead of the flat interim grey it shows today. Anywhere that terrain dips below the body's
nominal sea-level radius, a translucent, gently animated water surface should cover it, so the coastline
and ocean read as water rather than as a hole or a colour change on bare rock.

This is explicitly a first pass ("let's try") — an original, tunable colour ramp and a simple procedural
water shader, not a reconstruction of the original game's terrain or ocean shading (which is compiled code
and off-limits regardless of effort, per `CLAUDE.md` and ADR-013 — see Provenance below).

## Problem

`BodyRenderer.UpdateQuadsphereMesh` already swaps a body's mesh from Unity's primitive sphere to a
real, elevation-displaced quadsphere (plan 006 Milestone 2) once the camera is close enough to the
*focused* body. While that mesh is showing, the material is deliberately forced to a flat placeholder
colour (`QuadsphereInterimColor`, light grey) via the existing `UNITY_PASS_BODYLOD_FLAT` keyword —
`BodyRenderer.cs`'s own comment on that block says plainly: *"This is explicitly a placeholder — the plan
is a biome-colouring shader at this range once one exists, not to keep this flat grey forever."* This plan
is that next step, scoped to an elevation-driven ramp rather than the full biome system (see Provenance).

There is also no water anywhere in the engine today. Kerbin's elevation map (`kerbin_height_new`,
docs/14 §7.14.5) has `B = −1,500`, so a meaningful fraction of its texels decode to negative elevation
under the existing `texel/255 × A + B` formula (plan 006 §4) — those areas are real, already-sampled
"below sea level" ground with nothing rendered to indicate it.

## Provenance

Both pieces are original creative work against extracted *data* (the elevation maps, already specified
and read) and extracted *vocabulary* (shader property names/roles, `docs/02` §9, `docs/10` §1.4) — never
against the original's shader implementation or its ocean/terrain algorithm, which is compiled code with
no public specification (`docs/10` §1.3, ADR-013; restated at length in plan 006's own "What this plan
must not attempt" section). The colour thresholds below are this project's own design choice, tuned by
eye against the known elevation range plan 006 established (Kerbin currently spans roughly −1,500 m to
+3,500 m under the existing undershooting formula — see plan 006 §4), not derived from anything decoded.

Scoped to elevation only, not the decoded biome/land-class data (docs/14 §7.15, plan 006 Future
Enhancement 6) — the 11 named biomes and their colours are real corpus data but pulling them in means a
new reader in `Periapsis.Data` (nothing today parses that component) and a body→biome-index sampling story
of its own. That is worth doing later (see Future Enhancements) but is a materially bigger lift than "let's
try a shader," and this plan does not block on it.

## Solution

### A — Elevation-coloured terrain (replaces the interim flat grey, Kerbin only)

The quadsphere mesh generator (`data/Geometry/Quadsphere.cs`) already samples an elevation value in
metres at every vertex to compute its displaced radius — it just doesn't keep that value around once the
radius is computed. Carry it through as a fourth parallel array on `Quadsphere.MeshData` (alongside
`Positions`/`Uvs`/`Triangles`), bake it into the Unity mesh as a second UV channel (`mesh.uv2`, unused
today) in `QuadsphereMeshBuilder`, and read it back in `BodyLOD.shader` as a new per-vertex input.

Store the *raw, un-exaggerated* elevation in metres (not the dimensionless, `displacementScale`-multiplied
ratio the radius calculation uses) — decoupling the colour ramp's tuning from the geometry-exaggeration
knob means colour thresholds can be authored directly in metres (a shore band from 0–50 m, and so on)
independent of whatever visual exaggeration `heightDisplacementExaggeration` currently has dialled in, and
they don't need re-tuning every time that knob is touched.

In the shader, add a small ramp — a handful of `Color` properties (seafloor/shore tint, lowland, highland,
snow) and matching metre-valued height thresholds between them — and a new shader keyword
(`TERRAIN_COLOR`, alongside the existing `UNITY_PASS_BODYLOD_FLAT`/`HEIGHT_DEBUG` keywords already on this
shader) that, when enabled, computes the fragment's albedo from the ramp instead of sampling `_MainTex` or
using the single flat `_FlatColor`. Existing diffuse lighting and rim-light terms are unchanged — only the
albedo source differs. `BodyRenderer` enables this keyword (instead of the existing
`UNITY_PASS_BODYLOD_FLAT`/`_ShowFlat`/`QuadsphereInterimColor` combination) specifically for bodies in a
new small hardcoded set — Kerbin only at first, exactly the precedent `BodyColors`/`BodyMapNames` already
set for other small per-body tables in this file.

Bodies not in that set (Mun, Duna, and every other elevation-bearing body) keep today's interim flat grey
unchanged — this plan does not attempt a one-size-fits-all palette for ten different bodies in one pass.

### B — A procedural water sphere at sea level (Kerbin only)

Rather than trying to recolour the *same* terrain mesh where it dips below zero — which would just look
like blue-tinted dirt in a pit, not water, since there'd be no flat surface at the boundary — add a
**second, separate sphere** at exactly the body's undisplaced radius (elevation = 0), translucent, sitting
on top of the terrain mesh wherever the terrain dips inward and cut off by the terrain itself wherever it
rises above. This is the same structural idea the original game itself used (a separate ocean surface, not
a hole cut in the terrain) and it has a real practical advantage here: it needs none of the undecoded
`QuadRemoveMap` data plan 006 Future Enhancement 5 names as a gap ("is there land here, omit this ocean
quad") — the water sphere simply always exists at sea level, and land pokes up through it wherever the
already-decoded elevation says it should, with no need to know per-quad "is this land or sea" ahead of
time.

Concretely: a child `GameObject` under the body, reusing `GameObject.CreatePrimitive(PrimitiveType.Sphere)`
(already radius 0.5, matching `Quadsphere.Generate`'s own `baseRadius` default exactly, so it needs no
scale of its own beyond inheriting the parent's transform), given a new "Periapsis/Water" material, and
shown/hidden in lockstep with the quadsphere itself (same `IsShowingQuadsphere` gate `BodyRenderer`
already tracks) — water only appears where real terrain does, at Close tier, for the same reason the
interim grey placeholder was scoped that way. Shrink it a hair (a fraction of a percent) below exactly
`baseRadius` so it doesn't z-fight against terrain vertices that land precisely on the sea-level radius.

The water shader itself is original, simple, and deliberately doesn't attempt to sample any real ocean
texture (none exists to sample, and none would be redistributed if it did): a translucent colour with a
fresnel term (brighter/lighter at grazing angles, closer to the base tint face-on), lit by the same
directional sun light the rest of the scene uses so it darkens on the night side like everything else, and
a small animated ripple — a couple of overlapping sine waves perturbing the surface normal by world
position and `_Time`, cheap and textureless. No reflection, no real-time refraction, no interaction with
the terrain's own depth buffer (see Risk/Trade-offs) — a flat, lit, semi-transparent, gently rippling
sphere is the entire first pass.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Geometry/Quadsphere.cs` | Modify | `MeshData` gains a fourth parallel array, `ElevationsMetres` (0 everywhere when no sampler is given, matching every other "no elevation" fallback in this file). `Generate`/`EmitTriangle` thread the already-sampled elevation value through to it. |
| `unity/Assets/Periapsis/Scripts/QuadsphereMeshBuilder.cs` | Modify | `Build` bakes `data.ElevationsMetres` into `mesh.uv2` (unused today) so the shader can read it per-vertex. |
| `unity/Assets/Periapsis/Shaders/BodyLOD.shader` | Modify | New `TERRAIN_COLOR` keyword; new ramp properties (a handful of `Color`s and metre-valued thresholds); new TEXCOORD carrying the per-vertex elevation from `appdata`/`v2f` through to both `frag` (ForwardBase) and `fragAdd` (ForwardAdd). |
| `unity/Assets/Periapsis/Shaders/Water.shader` | New | The "Periapsis/Water" shader described in Solution B: fresnel tint, directional-light diffuse, procedural sine ripple, alpha blend. No textures. |
| `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` | Modify | New small hardcoded sets (`TerrainColorBodies`, `OceanBodies`; Kerbin/id 5 only in both, same precedent as `BodyColors`/`BodyMapNames`). `UpdateQuadsphereMesh` sets `TERRAIN_COLOR` + ramp properties for terrain-colour bodies instead of the existing flat-grey block; creates/shows/hides a child water sphere + "Periapsis/Water" material for ocean bodies, gated on the same `IsShowingQuadsphere` transition. |
| `tests/Periapsis.Data.Tests/QuadsphereTests.cs` | Modify | New assertions: `ElevationsMetres.Length == Positions.Length` always; all-zero with no sampler; constant-elevation sampler yields a constant, correctly-signed value (positive/negative) at every vertex. |
| `docs/00-project-plan.md` | Modify | §4.1's terrain entry and §4.2's shader entry both get a line recording this once it lands, per the working agreement to record the evidence, not just a checkmark. |

## Implementation Order

1. `Quadsphere.cs` — add `ElevationsMetres` to `MeshData`, thread it through `Generate`/`EmitTriangle`.
   Pure data-layer change, testable in isolation before anything Unity-side touches it.
2. `QuadsphereTests.cs` — cover the new array's invariants (see File Changes Summary) before building on
   top of it, same discipline plan 008 used for its own new kernel.
3. `QuadsphereMeshBuilder.cs` — bake `ElevationsMetres` into `mesh.uv2`.
4. `BodyLOD.shader` — add the `TERRAIN_COLOR` keyword, ramp properties, and the new TEXCOORD channel in
   both passes. Independent of Water.shader; can happen in either order relative to step 5.
5. `Water.shader` — new file, independent of steps 1–4 (no shared properties or vertex data with
   BodyLOD).
6. `BodyRenderer.cs` — wire both: wire `TerrainColorBodies` into `UpdateQuadsphereMesh`'s existing
   flat/textured branch, and add the water-sphere child object + `OceanBodies` gating alongside it.
7. Editor visual pass (see Verification) — tune the ramp thresholds and water tint by eye. Expect this
   step to take real iteration; per this project's own project-plan §0, Unity visual verification "cannot
   be delegated" and is exactly this kind of work.
8. `docs/00-project-plan.md` update.

## Verification

### Functional / visual tests (Editor — cannot be delegated, per project-plan §0)

1. **Kerbin, Close tier, quadsphere active**: ground shows a colour gradient — greenish/tan lowlands,
   grey-brown highlands, white at the highest sampled peaks — instead of flat grey.
2. **Kerbin coastline**: a translucent, faintly rippling water surface covers low-lying terrain; dry land
   pokes up through it in continuous, elevation-consistent shapes (not a hard cookie-cutter edge, since
   there's no separate land/sea mask driving this — the terrain mesh's own geometry is what breaks the
   water's surface).
3. **Day/night terminator, Kerbin**: both the terrain ramp and the water darken on the night side,
   consistent with the existing diffuse lighting the rest of `BodyLOD` already uses.
4. **Every other elevation-bearing body** (Mun, Duna, Eve, Moho, Tylo, Dres, Eeloo, Vall, Laythe):
   unchanged — still the interim flat grey quadsphere, no water sphere. Regression check that the new
   per-body sets don't leak onto bodies not in them.
5. **Bodies with no elevation map at all** (Gilly, Minmus, Ike, Bop, Pol, Jool, Sun): pixel-identical to
   before this plan — never touch the quadsphere path at all.
6. **Zooming out past `heightmapDistanceMultiplier`**: quadsphere and water both disappear together,
   Kerbin reverts to its textured/flat-blend primitive sphere exactly as it does today.

### Data tests

- `QuadsphereTests`: `ElevationsMetres` present, correctly sized, all-zero with no sampler, and
  sign-correct under a constant-elevation sampler (mirrors the existing `ConstantElevation_ScalesRadiusUniformly`
  test's fixture).

### Regression tests

- Every existing `QuadsphereTests` case still passes unmodified (`Positions`/`Uvs`/`Triangles` behaviour
  untouched).
- `BodyElevationSamplerTests`, `BodyHeightMapCatalogTests` unaffected — this plan doesn't touch the
  sampler or the catalogue, only what the mesh generator does with a value it already had.
- Non-quadsphere rendering (textured/flat-blend primitive spheres at System/Soi tiers, plan 004/005
  lighting) unchanged — `TERRAIN_COLOR` and the water sphere are both gated on the same
  quadsphere-visible condition that already exists.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Colour thresholds are an original guess, tuned against a known-undershooting elevation range (plan 006 §4) that itself may still change if the texel→metres rule is ever revisited. | Low | Expose thresholds as material floats (same pattern as `_HeightGradientScale`), so re-tuning after any future elevation-formula change is a value edit, not a shader rewrite. Explicitly labelled a first pass, not final art. |
| Water sphere and terrain mesh coincide exactly at elevation = 0, risking z-fighting right at the shoreline. | Low–Medium | Shrink the water sphere a fraction of a percent below `baseRadius` (a few tens of metres on Kerbin's ~600 km radius — imperceptible, avoids the coincident-depth case). |
| No interaction between the water shader and the terrain's actual depth (no soft edges, no depth-based colour falloff near shore). | Low | Explicitly out of scope for this pass — a flat lit translucent sphere is the whole ask ("let's try"). Named in Future Enhancements. |
| `TERRAIN_COLOR` adds a second per-vertex TEXCOORD and another keyword permutation to an already-branching shader (`UNITY_PASS_BODYLOD_FLAT`, `HEIGHT_DEBUG`). | Low | Keywords are `multi_compile`, each body only ever uses one combination at a time; no other body's material is affected. |
| Only Kerbin gets either feature — Eve and Laythe (also named as ocean-bearing in plan 006 Future Enhancement 5) stay grey/dry. | Low, deliberate | Matches the user's ask and keeps the ramp-tuning work to one body for this pass. `TerrainColorBodies`/`OceanBodies` are designed as sets specifically so adding Eve/Laythe later is a one-line addition, not a rewrite. |

## Future Enhancements

1. **Extend `TerrainColorBodies`/`OceanBodies` to Eve and Laythe**, with their own tuned thresholds/tints
   (Eve's terrain and seas are a very different colour story than Kerbin's; Laythe is almost all ocean).
2. **Biome-driven colouring** (docs/14 §7.15, plan 006 Future Enhancement 6) as a richer alternative or
   supplement to the elevation ramp, once a land-class reader exists in `Periapsis.Data` — the 11 named
   biomes and their colours are real, decoded corpus data, just not wired to anything yet.
3. **Depth-aware water** — soften the water/terrain intersection and tint water darker with depth, once a
   depth-texture or camera-relative-depth approach is worth the added complexity.
4. **`QuadRemoveMap`-informed ocean** (plan 006 Future Enhancement 5) — this plan's water sphere doesn't
   need it, but decoding `QuadRemoveMap` would still let a future pass omit fully-submerged terrain quads
   for a (marginal, GPU-only) triangle-count saving, not a visual one.
