# 009-terrain-color-and-water-shader-task.md — Implementation task

Read `docs/plans/009-terrain-color-and-water-shader.md` for full architectural context before starting.
This doc assumes that background; it does not repeat the reasoning, only what to build.

Follow existing conventions strictly (naming, doc-comment density and style, the way each touched file
already threads plan/section references through its comments). Stop before committing.

## Context files to read first

- `docs/plans/009-terrain-color-and-water-shader.md` — the plan this task implements.
- `docs/plans/006-body-elevation-maps.md` — the elevation formula, `_HeightGradientScale` precedent, and
  why elevation numbers are known to undershoot real peaks (relevant to threshold tuning).
- `data/Geometry/Quadsphere.cs` — the mesh generator this task extends. Read `Generate` and
  `EmitTriangle` fully; note `Positions`/`Uvs`/`Triangles` are three parallel arrays built up in lockstep
  inside `EmitTriangle` — the new array follows the same shape.
- `unity/Assets/Periapsis/Scripts/QuadsphereMeshBuilder.cs` — the Unity-side adapter; note the comment
  explaining why normals/tangents are recomputed rather than passed through (unrelated to this task, but
  explains the file's overall shape).
- `unity/Assets/Periapsis/Shaders/BodyLOD.shader` — the shader being extended. Note both passes
  (`ForwardBase`/`frag`, `ForwardAdd`/`fragAdd`) duplicate the same TBN/height-gradient logic — the new
  terrain-colour block needs a counterpart in both, mirroring how `_HeightMap` sampling already appears in
  both passes.
- `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` — read `CreateBody`, `UpdateQuadsphereMesh`, and the
  `BodyColors`/`BodyMapNames`/`BodyTextureNames` dictionaries (the precedent for the two new small
  per-body sets this task adds). Read the `QuadsphereInterimColor` remarks in full — that's the block this
  task's terrain-colour path replaces (for Kerbin only; other bodies keep it unchanged).
- `tests/Periapsis.Data.Tests/QuadsphereTests.cs` — existing test conventions/fixtures to extend rather
  than duplicate.

## Implementation blocks

### Block A — `Quadsphere.MeshData.ElevationsMetres` (data layer)

**File:** `data/Geometry/Quadsphere.cs`

Add a fourth array to `MeshData`, parallel to `Positions`/`Uvs`/`Triangles` (same length, same per-vertex
indexing), holding the raw elevation in metres sampled at that vertex — the same `elevation` local variable
`Generate`'s per-vertex loop already computes via `elevationMetresSampler`, before it gets divided by
`trueBodyRadiusMetres` and multiplied by `displacementScale` to become a radius. When
`elevationMetresSampler` is null, every entry is `0.0`, mirroring how the radius itself falls back to
`baseRadius` in that case.

`EmitTriangle` currently takes two parallel grids (`lonGrid`, `latGrid`) plus the position grid and threads
per-corner values through to the three output lists it appends to. Add a third parallel grid (elevation)
following the exact same shape, and a fourth output list alongside `positions`/`uvs`/`triangles` that
`Generate` converts to the final array before returning.

No public API of `Generate` changes — only `MeshData`'s shape grows. Nothing in `EquirectUv`/
`UnwrapLongitude` needs to touch elevation at all; it just needs to survive the same per-triangle
copy-out `EmitTriangle` already does for the other two grids.

**Depends on:** nothing. Do this first.

### Block B — `QuadsphereTests` coverage

**File:** `tests/Periapsis.Data.Tests/QuadsphereTests.cs`

Add tests, following the existing file's style (see `ConstantElevation_ScalesRadiusUniformly` for the
closest existing fixture):

- `ElevationsMetres.Length` equals `Positions.Length` for every existing size/subdivision case already
  covered by `VertexAndTriangleCounts_MatchFormula` (extend that test or add a sibling).
- With no `elevationMetresSampler` (the `NoElevationSampler_EveryVertexOnSphere` fixture), every entry of
  `ElevationsMetres` is exactly `0.0`.
- With a constant-elevation sampler (positive value), every entry of `ElevationsMetres` equals that
  constant exactly (it's the raw sampled value, not derived from the radius, so this should hold exactly,
  not just approximately).
- Repeat with a **negative** constant elevation, confirming the sign survives unchanged — this is the case
  that matters for "below sea level" and is worth its own explicit assertion rather than folding into the
  positive-value test.

**Depends on:** Block A (needs the new field to exist before it compiles).

### Block C — `BodyLOD.shader` terrain-colour ramp

**File:** `unity/Assets/Periapsis/Shaders/BodyLOD.shader`

Add:

- A new shader keyword, `TERRAIN_COLOR`, via `#pragma multi_compile _ TERRAIN_COLOR` in **both** passes
  (`ForwardBase` and `ForwardAdd`), alongside the existing `UNITY_PASS_BODYLOD_FLAT`/`HEIGHT_DEBUG`
  `multi_compile` lines.
- New properties in the `Properties` block: a small elevation-keyed colour ramp. Suggested shape — four
  `Color` properties (e.g. a seafloor/shore tint, a lowland tint, a highland tint, a snow tint) and three
  `Float` height thresholds in metres marking the boundaries between them (shore→lowland, lowland→highland,
  highland→snow). Exact property names are yours to choose; keep them consistent with this shader's
  existing `_PascalCase` convention (`_HeightGradientScale`, `_FlatColor`, etc).
- A new per-vertex input carrying the elevation value: add a field to `appdata` (both passes) sourced from
  `mesh.uv2.x` (Unity maps a mesh's second UV channel to `TEXCOORD1` in `appdata` by convention), and thread
  it through `v2f` (pick an unused `TEXCOORD` slot — `TEXCOORD5` works in both passes given the slots
  already in use) to both fragment functions.
- In `frag` (ForwardBase): when `TERRAIN_COLOR` is defined, compute the ramp's colour from the interpolated
  elevation (piecewise `lerp` between adjacent ramp colours based on which threshold band the elevation
  falls in) and use it as the albedo in place of both the `_MainTex` sample and `_FlatColor` — i.e. this
  keyword takes priority over the existing textured/flat branch entirely, but still goes through the
  existing diffuse (`diff * 0.7 + 0.3`) and rim-light terms exactly as `flatLit`/`texLit` do today, so
  lighting behaviour is shared, only the albedo source differs. Keep the existing `HEIGHT_DEBUG` early-out
  and the height-gradient normal computation untouched — the ramp is an albedo change layered on the
  existing lit result, not a replacement for the shading pipeline.
- In `fragAdd` (ForwardAdd): same ramp colour computation, multiplied by `diff` and returned, mirroring how
  `UNITY_PASS_BODYLOD_FLAT` already does `_FlatColor.rgb * diff` there.
- Default the four ramp colours and three thresholds to sensible values so the shader behaves reasonably
  even before `BodyRenderer` sets anything body-specific (this project's convention throughout this file —
  see `_HeightMap`'s `"black"` default, `_HeightGradientScale`'s `0` default — every property that gets set
  per-body from C# still has a safe default in the `Properties` block).

**Depends on:** nothing (independent of Blocks A/B — this is presentation-layer work against a vertex
channel that Block A/B establish the *data* for, but the shader source itself compiles and can be authored
without them; wiring happens in Block E).

### Block D — `Water.shader` (new file)

**File:** `unity/Assets/Periapsis/Shaders/Water.shader` (new)

A new shader, `"Periapsis/Water"`, structured similarly to `BodyLOD.shader`'s single-pass shape but
simpler — no normal map, no height map, no LOD-blend keyword. Properties:

- Shallow/base tint and a slightly different tint for grazing angles (fresnel), both `Color`.
- Overall alpha/transparency (`Range(0,1)`).
- Ripple amplitude, spatial frequency, and animation speed (`Float`s) for the procedural normal
  perturbation.

Vertex program: standard object→world→clip transform, pass world position and world normal through.

Fragment program: perturb the interpolated world normal using two or three overlapping sine terms driven
by world-space position and Unity's built-in `_Time` variable (no texture sampling anywhere in this
shader — original procedural motion only), compute a fresnel factor from the angle between the (perturbed)
normal and the view direction to `lerp` between the two tint colours, light the result with
`_WorldSpaceLightPos0` the same way `BodyLOD.shader`'s `frag` does (`saturate(dot(normal, lightDir))`,
with a similar ambient floor so the night side isn't pure black), and output that colour with the alpha
property as the alpha channel.

`SubShader` tags: `"RenderType"="Transparent" "Queue"="Transparent"`. Use `Blend SrcAlpha OneMinusSrcAlpha`
and `ZWrite Off` (standard alpha-blended transparency setup — without `ZWrite Off` the translucent sphere
would occlude terrain behind it in the depth buffer despite being see-through). Single pass is sufficient —
this project's directional sun light is the only light in the scene (`BodyRenderer._sunLight`), so there is
no `ForwardAdd` case to handle, unlike `BodyLOD.shader`.

**Depends on:** nothing. Fully independent new file.

### Block E — `BodyRenderer.cs` wiring

**File:** `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`

1. Bake the new `Quadsphere.MeshData.ElevationsMetres` array through `QuadsphereMeshBuilder.Build` into
   `mesh.uv2` — this half of Block E is really `QuadsphereMeshBuilder.cs` (see below), listed here because
   it has no independent reason to exist without the rest of this block's wiring.
2. Add two new small hardcoded sets near the existing `BodyColors` dictionary, following its exact
   commenting style: `TerrainColorBodies` and `OceanBodies` (both `{ 5 }` — Kerbin only, per the plan's
   explicit scope decision). Use `HashSet<int>` or an equivalent `Contains` check.
3. In `UpdateQuadsphereMesh`'s existing `if (showQuadsphere) { ... } else { ... }` block (the one that
   currently always sets `UNITY_PASS_BODYLOD_FLAT` + `_ShowFlat` + `QuadsphereInterimColor` on show, and
   clears them on hide): branch on `TerrainColorBodies.Contains(body.Id)`. For bodies in the set, on show,
   enable `TERRAIN_COLOR` instead of `UNITY_PASS_BODYLOD_FLAT`, and set the four ramp colours + three
   threshold floats (reasonable starting values — a sandy/tan shore, green lowland, grey-brown highland,
   white snow above roughly 2,000–3,000 m, matching the elevation range plan 006 §4 describes for Kerbin);
   on hide, disable `TERRAIN_COLOR` and restore whatever the else-branch already does for other bodies. For
   bodies **not** in the set, behaviour is completely unchanged from today.
4. Create a child water sphere for bodies in `OceanBodies`: in `CreateBody` (or lazily in
   `UpdateQuadsphereMesh`, whichever fits this file's existing lazy-creation pattern for the quadsphere
   mesh itself better), instantiate `GameObject.CreatePrimitive(PrimitiveType.Sphere)`, parent it under the
   body's own transform with local position zero and local scale slightly under `Vector3.one` (a fraction
   of a percent, per the plan's z-fighting mitigation — e.g. `0.998f`), assign a new `Material` using
   `Shader.Find("Periapsis/Water")`, and set its starting tint/alpha/ripple properties.
5. Tie the water sphere's active state to the same `showQuadsphere` transition `UpdateQuadsphereMesh`
   already computes — active exactly when the quadsphere itself is showing, inactive otherwise. Do **not**
   destroy/recreate it on every toggle; just flip `SetActive` alongside the mesh swap, same lifecycle as
   the rest of that method.
6. This block will need a small amount of new state on the `BodyDisplay` inner class (a reference to the
   water `GameObject`, or `null` for bodies not in `OceanBodies`) — follow the existing pattern there
   (`QuadsphereMesh`, `QuadsphereGenerationAttempted`, etc. are all nullable/optional per-body state already
   living on that class).

**Depends on:** Blocks A, B (for `ElevationsMetres`/`QuadsphereMeshBuilder`), C (for the `TERRAIN_COLOR`
keyword and property names it sets), D (for `"Periapsis/Water"` to resolve via `Shader.Find`). Do this
last.

### Block F — `QuadsphereMeshBuilder.cs`

**File:** `unity/Assets/Periapsis/Scripts/QuadsphereMeshBuilder.cs`

In `Build`, after the existing `mesh.uv = uvs;` line, narrow `data.ElevationsMetres` (double[]) to a
`Vector2[]` (elevation in `.x`, `0` in `.y` — Unity has no single-float `SetUVs` overload, so a `Vector2`
per Unity's own `uv2` convention is the natural fit) and assign it via `mesh.uv2 = ...` or
`mesh.SetUVs(1, ...)`. Guard the same way the rest of `Build` already guards `positions`/`sourceUvs` being
null/empty.

**Depends on:** Block A (the field must exist to read).

## Suggested parallelization

Blocks A→B are sequential (B needs A). C and D are each fully independent of everything else and of each
other. Once A, B, C, D are all done, E and F converge everything (F is small enough to fold into the same
pass as E, or do it first since E's step 1 needs it).

A reasonable split: one pass for **A + B + F** (data layer, sequential), one pass for **C**
(`BodyLOD.shader`), one pass for **D** (`Water.shader`) — these three can run in parallel — then **E**
once all three land.

## Acceptance criteria

- [ ] `Quadsphere.MeshData` has an `ElevationsMetres` array, same length as `Positions`, correctly
      populated (0 with no sampler; exact raw sampled value otherwise, not divided/scaled).
- [ ] New/extended `QuadsphereTests` cases pass, including the negative-elevation sign-preservation case.
- [ ] `QuadsphereMeshBuilder.Build` writes `ElevationsMetres` into the mesh's second UV channel.
- [ ] `BodyLOD.shader` compiles with the new `TERRAIN_COLOR` keyword, ramp properties, and elevation
      TEXCOORD in both `ForwardBase` and `ForwardAdd` passes, with safe defaults when nothing sets the new
      properties.
- [ ] `Water.shader` exists as `"Periapsis/Water"`, compiles, alpha-blends, and does not write depth.
- [ ] `BodyRenderer.cs` has `TerrainColorBodies`/`OceanBodies` sets (Kerbin/id 5 only) and wires both into
      `UpdateQuadsphereMesh` without changing behaviour for any body not in those sets.
- [ ] A water-sphere child object is created, parented, and shown/hidden in lockstep with the quadsphere
      for bodies in `OceanBodies`.
- [ ] `dotnet test Periapsis.sln` is green.
- [ ] Editor visual check (report back, don't just assume): Kerbin at Close tier shows a coloured terrain
      ramp and a translucent rippling water surface at low elevations; every other body is visually
      unchanged from before this task.

## Implementation notes

- No decompiled or reference-derived shader code anywhere — both shaders are original math against
  extracted vocabulary/data only, per `CLAUDE.md` and the plan's own Provenance section.
- Keep doc-comment density consistent with the files being touched — every one of them (`Quadsphere.cs`,
  `BodyRenderer.cs` especially) is heavily commented with plan/section cross-references; match that style
  rather than leaving new code bare.
- Do not touch `BodyElevationSampler.cs`, `BodyHeightMapCatalog.cs`, or `BodyHeightMapLoader.cs` — nothing
  in this task changes how elevation is read or bound, only what the already-sampled value is used for once
  the mesh generator has it.
- Do not attempt biome/land-class data in this task (see plan's Provenance and Future Enhancements) — the
  ramp is elevation-only.
- `dotnet test Periapsis.sln` after Blocks A/B/F land, before moving on — same discipline `Periapsis/CLAUDE.md`
  already states for any change touching `sim/`/`data/`.
- Unity-side changes (`unity/Assets/**/*.cs`, the two shaders) have no automated check — flag this clearly
  when reporting back, and expect an Editor visual pass from the user afterward (this project's own
  documented position: Unity visual verification can't be delegated).
