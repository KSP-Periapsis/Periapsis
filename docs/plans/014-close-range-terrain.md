# 014-close-range-terrain.md — The dirt under the pad should look like a coast, not a roof

**Status: superseded by plan 058** (2026-09-28): the rings, the 64-sub globe and the square punch are
removed; one quadtree terrain draws from the texture swap down to the pad. The 16-bit decal and site
levelling carry over unchanged. Original status follows.

**Status (before 058): implemented.** Closed after FreePlay iteration: 16-bit launch-site decal in
`BodyElevationSampler`, shared-vert rings below ~10 km, 64-sub displaced globe from
~100 km, square punch so globe/rings do not z-fight, star pulled onto the far clip at
Factor `1/6000`. Full-planet LOD remains 006 Milestone 3. Next product work is the
M2 sketches (015–018) when wanted.

**Revision.** First draft kept the 32-subdivision globe as the distant mesh and added two
fixed-density rings at Close. That still leaves a polyhedron on screen for the whole
ascent: the globe swap to the scaled-space texture does not happen until ~5 body radii
(~2 400 km altitude on the home body), and 32-sub edges are ~29 km. This revision
raises the globe floor, drives local mesh density from **camera altitude**, and spends
a modern vertex budget. Still not plan 006 Milestone 3 (no planet-wide quad tree).

## Goal

Stand on the launch pad (or fly a few kilometres off it) and see a **coastal plateau**
and a **shoreline with kilometre-scale bays**, not a single angled ramp from the
ocean up a mountain and not a 30 km-faceted coastline. Climb through low orbit and
still see a **round, displaced globe**, not a 32-sub silhouette that only looks
acceptable once it is replaced by the scaled-space texture. Same scene, same camera,
same Factor as plan 013. The stored height map is already fine; this plan gives it
enough vertices to show up at each altitude, and layers the space-centre's 16-bit
local decal so the pad sits on a bench instead of a hypotenuse.

## Problem

### What you see

After 013 the pad is at the right landmass and roughly the right height, so the
surface is finally in view. Three things are immediately wrong:

1. The space centre is **not flat**. The ground under the pad is a continuous
   slope that runs from the water up the inland mountain.
2. The **coastline is jagged** — long straight cuts, not the painted bays on the
   8K colour map.
3. From **low orbit through most of the climb** the focused body is still the
   32-subdivision displaced quadsphere. Facets stay obvious until the camera is
   far enough for `heightmapDistanceMultiplier` (default 5 × display radius) to
   swap back to the smooth textured primitive. Dropping to 32 before that swap
   is the wrong last mesh LOD.

Neither (1) nor (2) is a height-map bug, and none of the three is "we smoothed it
too much."

### Numbers (home body, FreePlay close-up)

| Source | Scale at the equator | What happens today |
|---|---|---|
| Global height `kerbin_height_new` | 4096 × 2048, **~920 m / texel** | Sampled, but only at globe vertices |
| Colour / diffuse | 8192 × 4096 | Painted shoreline much finer than the mesh |
| Body quadsphere | **32 subdivisions / cube face** (`FreePlay.unity`, `BodyRenderer.quadsphereSubdivisions`) | Edge ≈ `R × (π/2) / 32` ≈ **29 km**. Unique-vert cost 6 × N² × 2 × 3 = **36 864** verts |
| Quadsphere on-screen band | camera nearer than **5 × display radius** (`heightmapDistanceMultiplier`) | On the home body that is everything below ~2 400 km altitude — pad, LKO, and most of a gravity turn |
| Surface-mode globe | 96 subdivisions | Out of scope here (plan 007). ~10 km edges; still not a coast |
| Bicubic filter (plan 008) | Mitchell–Netravali **B=1, C=0** (cubic B-spline) | Softens ~2 texels (~2 km). Deliberately the blurriest cubic |
| Space-centre decal `ksc_decal_heightMap` | 1024 × 1024, **bpp = 2**, disc **~7.5 km** (`17` §3.3 `+28`) | **Not applied.** `SampleOne` skips `BytesPerTexel != 1` |

The launch complex is a few kilometres across. It sits on **one or two triangles**
whose corners are typically a coastal/ocean sample and an inland highland sample.
Linear interpolation between those is exactly "an angled slope up the mountain."
The water sphere is smooth; the land is a 30 km polyhedron. That is the jagged
shore.

The 8-bit global map **cannot** encode a paved plateau even at infinite mesh
density: one texel is ~1 km. Flatness at the space centre is the 16-bit local
decal (`14` §7.14.6 item 3; `17` §3.3). Without vertices at decal scale, that
map is unused even if we sampled it.

Raising `quadsphereSubdivisions` **alone** does not fix the pad. 128 still leaves
~7 km edges; matching the global map (~1 km vertices) on a **non-indexed**
cube-sphere is on the order of a thousand subdivisions — tens of millions of
unique vertices on one body. Impossible as a single globe, which is why plan 006
Milestone 2 shipped a coarse silhouette on purpose and named **Milestone 3
(camera-driven patches)** as a later, large plan.

Raising the globe **does** fix the mid-orbit silhouette. 32 was a 2011-era
budget. Unique-vert 128 is ~590 k vertices / ~1.2 M triangles, generated once
per focused body — a rounding error on a current GPU, and the last displaced
LOD before the textured primitive should still look round from a few radii out.

### Why this is its own plan, and why it is next

013 made the pad a real object at Factor → 1. That is what made the dirt
readable, and what made this failure obvious. 013 Future Enhancements 2–3
already named "terrain LOD" and "16-bit launch-site decals." Those are no
longer optional polish — they are the next thing you look at when you Play.

The M2 editor sketches (now 015–018) do not need this, but **M3 flight does**:
you cannot judge a gravity turn or a landing against a 30 km ramp, and you
cannot judge that turn against a polyhedron planet either.

## Decisions

1. **The globe floor is 128, not 32.** Default `quadsphereSubdivisions` (and the
   FreePlay scene value) becomes 128. 32 is retired for the solar-system camera.
   64 is not a shipping LOD either — the coarsest displaced mesh the player
   should see is 128; the next step out is the scaled-space textured primitive.
   This is **not** "the pad fix." It is the mid-orbit silhouette. Inspector-tunable;
   if first-approach hitch is ugly, 96 is the fallback, not 32. Surface mode stays
   at 96 (out of scope).
2. **Do not retune the bicubic kernel as the fix.** B=1 / C=0 stays. Sharper
   reconstruction (Catmull–Rom) is a later knob, not this plan.
3. **Not full-body PQS / Milestone 3.** No planet-wide quad tree, no crack-free
   global LOD, no off-thread streaming of the whole sphere, no live globe-N
   morph as you zoom. One focused body. Local clipmap rings around the surface
   point of interest, density chosen by **camera altitude**. Planet-wide LOD
   remains a later plan (006 M3).
4. **Terrain LOD is camera altitude in sim metres**, not `BodyLodTier`. Close /
   Soi / System still hide the rings at Soi / System (a 100 m grid at 2 000 km
   is wasted, and the textured primitive is the right far silhouette). Inside
   Close, altitude picks which rings exist and how large/fine they are.
   `camera.distance` is display units and moves with Factor; convert to
   surface-relative sim metres before comparing to thresholds.
5. **Same elevation seam as today.** Displacement, pad height, radar, and
   landing all go through `BodyElevationSampler`. When the decal is added, they
   pick it up together. Do not invent a second height reader in Unity.
6. **Mesh longitude stays the 013 convention.** Sample and place with
   `BodyFixedFrame.ToElevationSpherical` / quadsphere `atan2(X, Y)` after the
   Y↔Z swap. Geodetic `ToSpherical` is not a height-map coordinate.
7. **Independent design, ADR-013.** This is not a reconstruction of the
   original's PQS. We consume extracted maps (`14` §7.13–§7.14, `17` §3.3) with
   our own patch layout. Decal texel→metres is **not decoded** (`14` §7.13.2,
   §8 item 12). Ship an explicit, Inspector-tunable combine rule and never cite
   it as reverse-engineered.
8. **One camera, one scene, 013 Factor unchanged.** Surface mode (`G`) is
   untouched. No second universe.
9. **The local patch shares vertices.** A lat/lon (or ENU) grid can; the globe
   cannot, because of the antimeridian. Do not copy `Quadsphere`'s unique-vert
   rule onto the patch. Do not start sharing globe verts in this plan.
10. **Space-centre decal is in this plan**, not a follow-up. Without it the
    regional ring can fix the *coastline* but the pad will still not be a bench.

## Solution

### 1. A denser silhouette globe

Change the default (code + `FreePlay.unity`) from 32 to **128**. Water mesh
already regenerates at the same N; keep that coupling.

Unique-vert cost at 128: 6 × 128² × 2 × 3 = **589 824** vertices. Generated
lazily on first approach, as today. Do not swap globe N as altitude changes —
that hitch is worse than the extra triangles.

Keep `heightmapDistanceMultiplier = 5` unless Editor shows 128 still faceting
from that distance (it should not: 7 km edges at 2 400 km altitude are sub-pixel
on the limb). The ugly case was 29 km edges at 80 km altitude; 128 plus the
rings below is what replaces that.

### 2. A surface point of interest

Each frame, for the focused craft's attractor (or the focused body if no craft):

- Convert the craft (or camera look-at) into body-fixed, then into **elevation**
  lat/lon.
- That is the clipmap centre. When landed on the pad it is the pad.

No second origin. The patch is a child of the body's spin transform, same
`TryPlaceOnBody` family as the pad, so it co-rotates.

### 3. Altitude-driven clipmap rings

Not two fixed spacings that are either on or off. Two or three concentric
**shared-vert** grids whose **extent grows and spacing coarsens as the camera
climbs**, so triangle size stays roughly useful on screen and the near-horizon
is covered when you are in low orbit.

Driver: camera altitude above the body's ellipsoid, in sim metres
(`camera.distance / Factor − radius`, or equivalent from the look-at). Hysteresis
on the band edges so a 10 m bob does not rebuild.

Quantise both centre (to current cell size) and altitude (geometric steps,
about 1.4×) so a rebuild is a cell-step or a band-step, **never every
`LateUpdate`**.

Fixed quad counts, variable extent — constant vertex budget per ring:

| Ring | When | Half-extent seed | Quads / side | Spacing at that extent | Shared verts |
|---|---|---|---|---|---|
| **Regional** | Close, and altitude below ~400 km (Inspector) | `clamp(k × altitude, 40 km, 200 km)`, k ≈ 2.5 | 256 | ~300 m at 40 km, ~1.6 km at 200 km | 257² ≈ 66 k |
| **Detail** | Close, altitude below ~25 km | ~8–25 km (clamped fraction of regional) | 256 | ~60–200 m | ≈ 66 k |
| **Decal** | Close, altitude below ~8 km, and centre inside a launch-site disc (or a small margin) | the disc (~7.5 km on the home-body space centre) | 256–384 | ~40–60 m (map is ~15 m/texel; this is enough to *read* a plateau under a 40 m deck) | ≈ 66–148 k |

Seeds are Inspector-tunable. The numbers above are the fidelity/performance
starting point, not decoded constants.

Why this shape:

- From the **pad**, regional 40 km at ~300 m plus a 40–60 m decal disc turns
  painted bays into geometry and the 16-bit map into a bench.
- From **low orbit** (~80 km), regional grows toward 200 km at ~1.6 km
  spacing, so the ground under the craft is not a 7 km globe facet out to
  the near horizon. Horizon distance at 80 km is ~320 km; 200 km half-extent
  is a v1 skirt, not a full-limb stitch.
- From **high Close** (hundreds of km, still under the 5× swap) rings hide;
  the 128-sub globe is the picture, and it should look round.
- At **Soi / System / `M`**, rings off, globe or textured primitive as today
  (with the new 128 default whenever the quadsphere is showing).

Both (all) rings:

- Live in `data/` as a grid generator (positions + UVs + elevations), no
  `UnityEngine`.
- Are built by Unity into a real `Mesh`, parented to the body spin.
- Sample elevation through `BodyElevationSampler` so a decal that lands in the
  sampler is on the mesh the same frame.

Under the outermost live ring the globe must **not poke through**: either inset
its displaced radius in that footprint, or skip displacement on globe verts that
fall inside the regional disc and let the patch own the surface. Pick one and
test for a horizon seam; do not z-fight. Inner rings must not z-fight each
other (punch or a tiny radius bias).

Vertex budget near the pad, worst case: 128-sub globe (~590 k unique) + three
rings (~200 k shared) ≈ 0.8 M verts. Draw cost is fine; the constraint is
**do not regenerate the globe**, and **do not regenerate rings every frame**.

### 4. Launch-site decal in the sampler

`BodyHeightMapCatalog` only reads `_Height` (`scriptId BFD85A1B…`). The
space-centre decal is a **different** component (`14` §7.14.6
`C05DC8FF1BFE2755789E2FC8FB2A6240`, `17` §3.3). New reader, same
`SerializedFile` habits:

- Resolve the map `PPtr` at `+52` to `ksc_decal_heightMap` (1024 × 1024, bpp 2).
- Carry the stored scalars that are actually known: disc radius `+28` (7500),
  the direction triple at `+36` (same frame as `17` §3.1), and the leftover
  floats at `+48` / `+64` / `+84` as **opaque scale candidates**, not named
  physics.

`SampleOne` today returns 0 contribution for `BytesPerTexel != 1`. Add a
16-bit path:

- Unsigned 16-bit texel. **Little-endian first** (the rest of the container is
  LE). If Editor shows inverted relief (craters as hills, ocean as a wall),
  flip to BE in the same function — one boolean, tested visually, recorded in
  the reader comment. Do not decompile anything to pick the endianness.
- Combine rule, independent design, Inspector-exposed defaults: inside the
  disc, `elevation = global + decalScaled`, with `decalScaled` from
  `texel / 65535` times a metres knob seeded from the most plausible stored
  scalar (try `+48` = 220 as the first seed). If that undershoots or overshoots
  the visible plateau, tune the knob; do not invent a second formula in Unity.
- Outside the disc, global only. Soft edge of a few hundred metres so the
  regional ring does not show a cliff at 7.5 km.

Pad resolve, radar, and `ContactRadius` then sit on the decal bench
automatically. `StockPadHeightAbovePlateauMetres` (24.835) stays the deck
offset above *that* ground.

### 5. What this is not

- Not Surface mode's walking mesh.
- Not ground-facility Unity `Mesh` buildings (standing-plan item 24).
- Not `_HeightNoise`, `QuadRemoveMap`, land-class scatter, or `8KIndex`.
- Not a tweak to `heightDisplacementExaggeration` (keep 1 at the pad).
- Not sharing vertices on the globe, and not a third globe-N that morphs with
  zoom.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Geometry/SurfacePatch.cs` | New | Shared-vert lat/lon (or ENU) grid: positions, UVs, elevations. Engine-agnostic. |
| `tests/Periapsis.Data.Tests/SurfacePatchTests.cs` | New | Spacing, vertex sharing, winding, UV continuity, elevation callback used. |
| `data/Scene/LaunchSiteDecalCatalog.cs` | New | Read `14` §7.14.6 / `17` §3.3 instances; resolve bpp=2 map + disc + scalars. |
| `data/Scene/BodyElevationSampler.cs` | Modify | 16-bit sample path; add decal contribution inside the disc; keep 8-bit path bit-identical outside. |
| `tests/Periapsis.Data.Tests/BodyElevationSamplerTests.cs` | Modify | 16-bit + combine + "outside disc unchanged." |
| `sim/Frames/BodyFixedFrame.cs` | Touch only if the patch needs a documented ENU helper | Prefer reuse of `ToElevationSpherical` / `ToCartesian`. |
| `unity/…/BodyRenderer.cs` | Modify | Default globe N 128; build/parent/hide altitude rings; inset or undislodge the globe under them. |
| `unity/Assets/Periapsis/Scenes/FreePlay.unity` | Modify | `quadsphereSubdivisions: 128`. |
| `unity/…/QuadsphereMeshBuilder.cs` | Reuse or small helper | Upload a shared-vert mesh; do not flatten the patch through the unique-vert globe path. |
| `unity/…/BodyHeightMapLoader.cs` | Modify | Ensure catalog also loads decal bindings (or a sibling loader). |
| `unity/…/Surface/SurfaceModeController.cs` | Comment only, if the tooltip still says BodyRenderer is 32 | Do not change Surface behaviour or its 96. |
| `tests/Periapsis.Sim.Tests/DemoFreePlaySessionFlightTests.cs` | Modify if sampler growth changes pad height | Pad still stock lat/lon; height follows the (now decaled) ground + 24.835. |
| `docs/00-project-plan.md` | Modify | 014 is current M3 work; 006 M3 remains the later full-planet LOD. Record the 128 floor and altitude rings. |

## Implementation Order

1. **Grid generator + tests** in `data/`. No Unity. Prove shared verts, spacing,
   and that the elevation callback is the only height source.
2. **Globe floor 128.** Code default + FreePlay scene. Play from LKO: the
   focused body should look rounder *before* any ring exists. Water still
   matches N. Surface mode untouched.
3. **Regional ring in FreePlay**, extent from camera altitude, parented to the
   focused body's spin. Inset or skip globe displacement under it. Play: from
   the pad, coastline starts to match the painted map; from ~80 km, a coarse
   skirt covers the near ground instead of 7 km globe facets.
4. **Decal catalog + 16-bit sample + combine** in `BodyElevationSampler`.
   Unit-test the math; Play-test endianness and the metres knob until the
   bench under the pad is flat-ish, not a ramp.
5. **Detail + decal rings** at the low-altitude bands, same sampler. Pad deck
   25 m above that dirt. Confirm radar `alt` ≈ 25 on the pad.
6. **LOD show/hide + rebuild budget.** Rings follow altitude bands with
   hysteresis; hide at Soi / System. Confirm no per-frame rebuild and no seam
   hole you can fall through in sim (contact still uses the sampler, not the
   Unity mesh).

## Verification

### Functional (Editor — cannot be delegated)

- On the pad: ground is a **bench**, not a roof-slope into the mountain.
  Deck still ~25 m above dirt.
- Look toward the water: shoreline has **bays at ~1 km**, not 30 km chords.
  Colour map and geometry agree on where the coast is.
- Climb through LKO (~80 km): planet is **not** a 32-sub polyhedron. Globe is
  128; a regional skirt covers the near ground. No 29 km facets on the
  surface under the craft.
- Climb toward the texture swap (~5 radii): 128-sub globe still looks round
  on the limb; then the textured primitive takes over. There is no 32-sub
  "last step."
- Climb to Soi / press `M`: rings hide; globe or primitive as appropriate;
  no leftover high-res island in orbit view.
- Hop off the pad and land a few kilometres inland: contact matches the
  visible dirt (same sampler).

### Unit

- Patch vertex count = `(n+1)²` for an `n × n` quad grid (shared verts).
- Adjacent cells share the exact same corner positions.
- Sampler: bpp=1 sample unchanged when no decal; inside disc, elevation
  differs by the scaled 16-bit term; outside disc, equal to global-only.
- Pad geodetic lat/lon unchanged; radius = ground(decal) + 24.835.

### Regression

- 013 Factor, `M`, craft icons, moon hide, exaggeration taper: unchanged.
- Distant / non-focused bodies still primitive globes (quadsphere only on
  the focused body, as today).
- Surface mode (`G`) unchanged (still 96-sub, still its own mesh).
- `dotnet test Periapsis.sln` green; `unity/sync-plugins.ps1` before Play.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Decal endianness / scale is `[P]`/`[H]` | High for "flat pad" | LE first, one flip boolean, metres knob seeded from stored scalars; visual accept, never "decoded" |
| Horizon seam between patch and globe | Medium | Inset globe under the disc; accept a soft skirt rather than a perfect stitch |
| Patch rebuild hitch if recentred every frame | Medium | Quantise centre to cell size and altitude to geometric steps; rebuild only on step |
| First-approach hitch at globe N=128 | Medium | Lazy, once per body, as today. Fallback Inspector value 96, not 32 |
| 40–60 m still coarse vs a 40 m deck | Low | Enough to read a bench; facility meshes are item 24 |
| Rings z-fight each other | Medium | Inner ring slightly above outer, or outer punched out inside the inner disc |
| Sampler change moves the parked craft | Medium | Same seam as 012/013; tests lock stock lat/lon + deck offset |
| Scope creeps into full-planet LOD | High | Rings around one POI, one body, Close only, one globe N. 006 M3 stays a later plan |
| LKO horizon beyond 200 km still shows globe facets | Low for v1 | Named; widening the regional clamp is an Inspector knob, not a new plan |

## Future Enhancements

1. Full-body camera-driven quadsphere LOD (plan 006 Milestone 3).
2. Catmull–Rom (or other interpolating) reconstruction instead of B=1 / C=0.
3. Island airfield and other `bpp = 2` sites with the same catalog.
4. `_HeightNoise` / detail noise (006 Future Enhancement 7).
5. Surface-mode walking mesh reused from this grid (currently 96-sub globe).
6. Ground-facility scene meshes (standing-plan item 24) sitting *on* this bench.
7. Shared-vert globe (seam-only duplication) so N can climb past 128 without
   unique-vert cost.
8. Off-thread globe generate so the 128 hitch is invisible.

## Out of scope

- Morphing globe N with zoom, or shipping 32 / 64 as a visible flight LOD.
- Changing 013 Factor policy or adding a second camera.
- Surface mode (`G`) behaviour.
- Multi-part craft (sketch 015).
- Editor (sketches 017–018).
- Stock shaders, land-class / `8KIndex`, scatter rocks.
- Reconstructing PQS, noise functions, or any compiled terrain algorithm.
