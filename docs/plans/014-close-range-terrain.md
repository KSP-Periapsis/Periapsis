# 014-close-range-terrain.md — The dirt under the pad should look like a coast, not a roof

## Goal

Stand on the launch pad (or fly a few kilometres off it) and see a **coastal plateau**
and a **shoreline with kilometre-scale bays**, not a single angled ramp from the
ocean up a mountain and not a 30 km-faceted coastline. Same scene, same camera,
same Factor as plan 013. The stored height map is already fine; this plan gives it
enough vertices to show up, and layers the space-centre's 16-bit local decal so
the pad sits on a bench instead of a hypotenuse.

## Problem

### What you see

After 013 the pad is at the right landmass and roughly the right height, so the
surface is finally in view. Two things are immediately wrong:

1. The space centre is **not flat**. The ground under the pad is a continuous
   slope that runs from the water up the inland mountain.
2. The **coastline is jagged** — long straight cuts, not the painted bays on the
   8K colour map.

Neither is a height-map bug and neither is "we smoothed it too much."

### Numbers (home body, FreePlay close-up)

| Source | Scale at the equator | What happens today |
|---|---|---|
| Global height `kerbin_height_new` | 4096 × 2048, **~920 m / texel** | Sampled, but only at globe vertices |
| Colour / diffuse | 8192 × 4096 | Painted shoreline much finer than the mesh |
| Body quadsphere | **32 subdivisions / cube face** (`FreePlay.unity`, `BodyRenderer.quadsphereSubdivisions`) | Edge ≈ `R × (π/2) / 32` ≈ **29 km** |
| Surface-mode globe | 96 subdivisions | Still ≈ 10 km edges; out of scope here |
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

Raising `quadsphereSubdivisions` does not fix this. 64 or 96 still leaves
10–15 km edges. Matching the global map (~1 km vertices) on a **non-indexed**
cube-sphere (6 × N² × 2 × 3 unique verts) is on the order of a thousand
subdivisions — tens of millions of vertices on one body. Impossible as a single
globe, which is why plan 006 Milestone 2 shipped a coarse silhouette on purpose
and named **Milestone 3 (camera-driven patches)** as a later, large plan.

### Why this is its own plan, and why it is next

013 made the pad a real object at Factor → 1. That is what made the dirt
readable, and what made this failure obvious. 013 Future Enhancements 2–3
already named "terrain LOD" and "16-bit launch-site decals." Those are no
longer optional polish — they are the next thing you look at when you Play.

The M2 editor sketches (now 015–017) do not need this, but **M3 flight does**:
you cannot judge a gravity turn or a landing against a 30 km ramp.

## Decisions

1. **Do not raise the global subdivision count as the fix.** The 32-sub globe
   stays the distant / silhouette mesh. 014 adds a *local* mesh.
2. **Do not retune the bicubic kernel as the fix.** B=1 / C=0 stays. Sharper
   reconstruction (Catmull–Rom) is a later knob, not this plan.
3. **Not full-body PQS / Milestone 3.** No planet-wide quad tree, no crack-free
   global LOD, no off-thread streaming of the whole sphere. One focused body,
   a clipmap of **two rings** around the surface point of interest. Planet-wide
   LOD remains a later plan (006 M3).
4. **Same elevation seam as today.** Displacement, pad height, radar, and
   landing all go through `BodyElevationSampler`. When the decal is added, they
   pick it up together. Do not invent a second height reader in Unity.
5. **Mesh longitude stays the 013 convention.** Sample and place with
   `BodyFixedFrame.ToElevationSpherical` / quadsphere `atan2(X, Y)` after the
   Y↔Z swap. Geodetic `ToSpherical` is not a height-map coordinate.
6. **Independent design, ADR-013.** This is not a reconstruction of the
   original's PQS. We consume extracted maps (`14` §7.13–§7.14, `17` §3.3) with
   our own patch layout. Decal texel→metres is **not decoded** (`14` §7.13.2,
   §8 item 12). Ship an explicit, Inspector-tunable combine rule and never cite
   it as reverse-engineered.
7. **One camera, one scene, 013 Factor unchanged.** Surface mode (`G`) is
   untouched. No second universe.
8. **The local patch shares vertices.** A lat/lon (or ENU) grid can; the globe
   cannot, because of the antimeridian. Do not copy `Quadsphere`'s unique-vert
   rule onto the patch.
9. **Space-centre decal is in this plan**, not a follow-up. Without it the
   regional ring can fix the *coastline* but the pad will still not be a bench.

## Solution

### 1. A surface point of interest

Each frame, for the focused craft's attractor (or the focused body if no craft):

- Convert the craft (or camera look-at) into body-fixed, then into **elevation**
  lat/lon.
- That is the clipmap centre. When landed on the pad it is the pad.

No second origin. The patch is a child of the body's spin transform, same
`TryPlaceOnBody` family as the pad, so it co-rotates.

### 2. Two rings, two densities

**Regional ring.** A regular grid covering ~40–80 km on a side, vertex spacing
**≤ 1 km** (at or slightly finer than the global texel). This is what turns the
painted coastline into geometry.

**Decal ring.** When a launch-site decal disc contains the centre (home-body
space centre: ~7.5 km radius from `17` §3.3), a second denser grid over that
disc, vertex spacing **≤ 100 m** (1024 texels / 15 km ≈ 15 m is the map; 100 m
is enough to *read* a plateau under a 40 m deck). Island-airfield and other
`14` §7.14.6 `bpp = 2` sites use the same path if their binding is present;
v1 may ship only the home-body space-centre binding and leave the table
extensible.

Both rings:

- Live in `data/` as a grid generator (positions + UVs + elevations), no
  `UnityEngine`.
- Are built (or rebuilt when the centre moves more than half a cell) by Unity
  into a real `Mesh`, parented to the body spin.
- Sample elevation through `BodyElevationSampler` so a decal that lands in the
  sampler is on the mesh the same frame.

Outside the regional ring the existing 32-sub globe remains. Under the rings
the globe must **not poke through**: either inset its displaced radius in that
footprint, or skip displacement on globe verts that fall inside the regional
disc and let the patch own the surface. Pick one and test for a horizon seam;
do not z-fight.

### 3. Launch-site decal in the sampler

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

### 4. When the patch is on

Show the rings at **Close** tier (camera near the focused body's surface),
including pad rest at Factor ≈ 1. Hide them at Soi / System — the 32-sub globe
is the right silhouette there, and a 100 m grid at 2 000 km is wasted.

Rebuild cost: a 128 × 128 regional + a 160 × 160 decal ring is tens of
thousands of shared-vert triangles, once per cell-step, not per frame. Do not
regenerate every `LateUpdate`.

### 5. What this is not

- Not Surface mode's walking mesh.
- Not ground-facility Unity `Mesh` buildings (standing-plan item 24).
- Not `_HeightNoise`, `QuadRemoveMap`, land-class scatter, or `8KIndex`.
- Not a tweak to `heightDisplacementExaggeration` (keep 1 at the pad).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Geometry/SurfacePatch.cs` | New | Shared-vert lat/lon (or ENU) grid: positions, UVs, elevations. Engine-agnostic. |
| `tests/Periapsis.Data.Tests/SurfacePatchTests.cs` | New | Spacing, vertex sharing, winding, UV continuity, elevation callback used. |
| `data/Scene/LaunchSiteDecalCatalog.cs` | New | Read `14` §7.14.6 / `17` §3.3 instances; resolve bpp=2 map + disc + scalars. |
| `data/Scene/BodyElevationSampler.cs` | Modify | 16-bit sample path; add decal contribution inside the disc; keep 8-bit path bit-identical outside. |
| `tests/Periapsis.Data.Tests/BodyElevationSamplerTests.cs` | Modify | 16-bit + combine + "outside disc unchanged." |
| `sim/Frames/BodyFixedFrame.cs` | Touch only if the patch needs a documented ENU helper | Prefer reuse of `ToElevationSpherical` / `ToCartesian`. |
| `unity/…/BodyRenderer.cs` | Modify | Build/parent/hide the two rings; inset or undislodge the globe under them. |
| `unity/…/QuadsphereMeshBuilder.cs` | Reuse or small helper | Upload a shared-vert mesh; do not flatten the patch through the unique-vert globe path. |
| `unity/…/BodyHeightMapLoader.cs` | Modify | Ensure catalog also loads decal bindings (or a sibling loader). |
| `tests/Periapsis.Sim.Tests/DemoFreePlaySessionFlightTests.cs` | Modify if sampler growth changes pad height | Pad still stock lat/lon; height follows the (now decaled) ground + 24.835. |
| `docs/00-project-plan.md` | Modify | 014 is current M3 work; 006 M3 remains the later full-planet LOD. |

## Implementation Order

1. **Grid generator + tests** in `data/`. No Unity. Prove shared verts, spacing,
   and that the elevation callback is the only height source.
2. **Regional ring in FreePlay.** Parent to the focused body's spin. Inset or
   skip globe displacement under it. Play: coastline should start to look like
   the painted map within ~50 km of the pad.
3. **Decal catalog + 16-bit sample + combine** in `BodyElevationSampler`.
   Unit-test the math; Play-test endianness and the metres knob until the
   bench under the pad is flat-ish, not a ramp.
4. **Decal ring** at ≤ 100 m spacing, same sampler. Pad deck 25 m above that
   dirt. Confirm radar `alt` ≈ 25 on the pad.
5. **LOD show/hide** with Close vs Soi/System. Confirm no per-frame rebuild
   and no seam hole you can fall through in sim (contact still uses the
   sampler, not the Unity mesh).

## Verification

### Functional (Editor — cannot be delegated)

- On the pad: ground is a **bench**, not a roof-slope into the mountain.
  Deck still ~25 m above dirt.
- Look toward the water: shoreline has **bays at ~1 km**, not 30 km chords.
  Colour map and geometry agree on where the coast is.
- Climb to Soi / press `M`: rings hide; globe silhouette is today's 32-sub
  shape; no leftover high-res island in orbit view.
- Hop off the pad and land a few kilometres inland: contact matches the
  visible dirt (same sampler).

### Unit

- Patch vertex count = `(n+1)²` for an `n × n` quad grid (shared verts).
- Adjacent cells share the exact same corner positions.
- Sampler: bpp=1 sample unchanged when no decal; inside disc, elevation
  differs by the scaled 16-bit term; outside disc, equal to global-only.
- Pad resolve still at stock geodetic lat/lon; radius = ground(decal) + 24.835.

### Regression

- 013 Factor, `M`, craft icons, moon hide, exaggeration taper: unchanged.
- Distant bodies still 32-sub (or primitive) globes.
- Surface mode (`G`) unchanged.
- `dotnet test Periapsis.sln` green; `unity/sync-plugins.ps1` before Play.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Decal endianness / scale is `[P]`/`[H]` | High for "flat pad" | LE first, one flip boolean, metres knob seeded from stored scalars; visual accept, never "decoded" |
| Horizon seam between patch and globe | Medium | Inset globe under the disc; accept a soft skirt rather than a perfect stitch |
| Patch rebuild hitch if recentred every frame | Medium | Quantise centre to cell size; rebuild only on cell step |
| 100 m still coarse vs a 40 m deck | Low | Enough to read a bench; facility meshes are item 24 |
| Two rings z-fight each other | Medium | Decal ring slightly above regional, or regional punched out inside the disc |
| Sampler change moves the parked craft | Medium | Same seam as 012/013; tests lock stock lat/lon + deck offset |
| Scope creeps into full-planet LOD | High | Two rings, one body, Close only. 006 M3 stays a later plan |

## Future Enhancements

1. Full-body camera-driven quadsphere LOD (plan 006 Milestone 3).
2. Catmull–Rom (or other interpolating) reconstruction instead of B=1 / C=0.
3. Island airfield and other `bpp = 2` sites with the same catalog.
4. `_HeightNoise` / detail noise (006 Future Enhancement 7).
5. Surface-mode walking mesh reused from this grid (currently 96-sub globe).
6. Ground-facility scene meshes (standing-plan item 24) sitting *on* this bench.

## Out of scope

- Raising `quadsphereSubdivisions` on the globe.
- Changing 013 Factor policy or adding a second camera.
- Surface mode (`G`).
- Multi-part craft (sketch 015).
- Editor (sketches 016–017).
- Stock shaders, land-class / `8KIndex`, scatter rocks.
- Reconstructing PQS, noise functions, or any compiled terrain algorithm.
