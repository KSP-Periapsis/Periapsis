# 014 — Close-range terrain — Task

**Status: implemented.** Do not re-run these blocks. As shipped, the close globe stays
at mid N (64); rings provide near-field dirt below ~10 km. Next: sketches 015–017 when
wanted.

Read [`docs/plans/014-close-range-terrain.md`](014-close-range-terrain.md) first.
That document is the revised architecture (128-sub globe floor, altitude-driven
rings). Do not implement the first-draft "keep 32, two fixed rings" shape.

**Standing rules.** Zero `UnityEngine` in `sim/` and `data/`. Unity scripts are
C# 9. Stop before committing. `dotnet test Periapsis.sln` after `data/`/`sim/`;
`unity/sync-plugins.ps1` before Play. No trademarks in new prose or identifiers
(`docs/06-terminology.md`); quote data literals (`ksc_decal_heightMap`,
`kerbin_height_new`) as data.

**Do not.** Ship 32 or 64 as a visible solar-system-camera globe LOD. Morph
globe N with zoom. Change the Mitchell–Netravali B=1 / C=0 kernel. Touch
Surface mode behaviour (96 stays; tooltip may mention 128 if it still says 32).
Add a second camera or scene. Build planet-wide PQS / 006 Milestone 3. Invent
a second height reader in Unity. Cite a decal texel→metres rule as decoded.
Decompile anything. Drive ring density from `BodyLodTier` alone — altitude in
sim metres is the driver inside Close.

**Read first.** The plan; `docs/14-planetary-scene-data.md` §7.13–§7.14.6;
`docs/17-ksc-facility-data.md` §3.3; `data/Geometry/Quadsphere.cs` (do **not**
copy unique-vert emission); `data/Scene/BodyElevationSampler.cs`,
`BodyHeightMapCatalog.cs`, `SceneMapAsset.cs`; `sim/Frames/BodyFixedFrame.cs`
(`ToElevationSpherical`); `sim/Bodies/SurfaceQuery.cs`;
`unity/…/BodyRenderer.cs` (`TryGenerateQuadsphereMesh`, `UpdateQuadsphereMesh`,
`TryPlaceOnBody`, `quadsphereSubdivisions`, `heightmapDistanceMultiplier`);
`unity/…/QuadsphereMeshBuilder.cs`; `unity/…/BodyHeightMapLoader.cs`;
`unity/…/SolarSystemCamera.cs` (distance is display units; Factor is
`WorldScale.Factor`).

---

## Block 1 — Shared-vert surface patch in `data/`

**Files:** `data/Geometry/SurfacePatch.cs` (new),
`tests/Periapsis.Data.Tests/SurfacePatchTests.cs` (new)

### Build

A static generator. Inputs: centre lat/lon (elevation convention), half-extent
metres, quad count per side, a body radius, and an elevation callback
`(lat, lon) → metres` — the same shape `Quadsphere.Generate` already uses.

Output: shared-vert mesh data (positions, indices, UVs, per-vertex elevation).
Positions are body-fixed Cartesian, Y-up or Z-up documented in the type to
match how Unity will parent them (prefer the same Y-up the quadsphere already
emits so `BodyFixedToMeshLocal` math stays one swap). Vertex spacing at the
centre must match `extent / quads`. Do **not** unique-vert every triangle.

### Tests

- `(n+1)²` verts for an `n × n` quad grid; `n² × 2` triangles.
- Two adjacent quads share corner positions bit-identically.
- Elevation callback is invoked (a spike at centre is visible on the centre
  vertex, not averaged away by the generator itself).
- Degenerate inputs (`n < 1`, non-positive extent/radius) throw or return
  empty — pick one and test it.

### Accept

`dotnet test` green on the new class. No Unity types.

---

## Block 2 — Globe floor 128

**Files:** `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` (default
`quadsphereSubdivisions`), `unity/Assets/Periapsis/Scenes/FreePlay.unity`,
tooltip on `SurfaceModeController` only if it still claims BodyRenderer is 32.

### Build

Default and scene value **128**. Tooltip on `quadsphereSubdivisions` must stop
advertising 32 as the tuned distant LOD. Water mesh already follows N; do not
break that. Do not regenerate at other N as the camera moves.
`heightmapDistanceMultiplier` stays 5 unless this block's Play pass shows 128
faceting from that distance (it should not — ask before changing the
multiplier).

### Accept

Editor: from ~80 km on the home body, the focused globe is visibly rounder
than today's 32-sub, *before* any ring exists. `M` / far zoom still swaps to
the textured primitive. Surface mode still 96. `dotnet test` green. Sync
plugins.

---

## Block 3 — Regional ring, extent from camera altitude

**Files:** `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`,
mesh upload helper (reuse `QuadsphereMeshBuilder` only if it can take a
shared-vert mesh; otherwise a small sibling builder — Unity C# 9)

### Build

When the focused body is at Close **and** camera altitude (sim metres above
ellipsoid) is below the regional cutoff (~400 km, Inspector), build one
regional `SurfacePatch`:

- Centre = focused craft's elevation lat/lon (pad when landed).
- Half-extent = `clamp(k × altitude, 40 km, 200 km)`, k ≈ 2.5, Inspector.
- Quad count fixed (256). Spacing therefore coarsens as you climb.
- Parent to the body's **spin** transform.
- Sample via `BodyElevationSampler.TryGetElevationMetres` using elevation
  longitude (`ToElevationSpherical`).

Hide or undislodge the globe under that disc so it cannot poke through. Do
not regenerate every frame: quantise the centre to a cell **and** altitude to
a geometric step (~1.4×); rebuild only when those change (or on first Close).

Hide the ring at Soi / System, and when altitude is above the cutoff (128-sub
globe only).

### Accept

Editor: from the pad, nearby coastline is no longer 30 km chords. From
~80 km, a coarser, larger skirt covers the near ground. Orbit / `M`: ring
gone. `dotnet test` still green. Sync plugins.

---

## Block 4 — Launch-site decal catalog + 16-bit sample

**Files:** `data/Scene/LaunchSiteDecalCatalog.cs` (new),
`data/Scene/BodyElevationSampler.cs`,
`tests/Periapsis.Data.Tests/` (new or extend existing),
`unity/…/BodyHeightMapLoader.cs` (wire the catalog next to `_Height`)

### Build

Read component `C05DC8FF…` per `14` §7.14.6 / `17` §3.3. Resolve map `PPtr`
`+52`. Keep disc radius (`+28`), centre direction (`+36`), and the extra
scalars as stored numbers.

Sampler: if a decal binding covers this body and the query lat/lon is inside
the disc, add a 16-bit contribution. Unsigned 16-bit, little-endian first.
`elevation = global + (texel/65535) * metresKnob`. Soft-edge the disc.
`BytesPerTexel == 1` path **unchanged** when no decal applies.

Metres knob defaults: seed from the most plausible stored scalar (try `+48`).
Do not name it as a decoded formula.

### Tests

- Synthetic bpp=2 map: inside disc differs from global-only; outside matches
  global-only to ULP.
- LE unpack of a known two-byte pattern.
- Existing constant-field / wrap tests still pass.

### Accept

`dotnet test` green. Editor: with only this block (regional ring still on the
8-bit map plus a now-live decal sample) the pad bench should start to flatten
once Block 5 exists; if you Play after this block alone, the *globe* will not
show it — that is expected.

---

## Block 5 — Detail ring + decal ring + pad height

**Files:** `unity/…/BodyRenderer.cs`,
`sim/Presentation/DemoFreePlaySession.cs` only if pad resolve needs to keep
using the (now richer) sampler — it already should.

### Build

**Detail ring.** Close and altitude below ~25 km. Half-extent ~8–25 km, 256
quads, same sampler. Punch or raise so it does not z-fight the regional ring.

**Decal ring.** Close, altitude below ~8 km, and centre inside a decal disc
(or a small margin). Cover the disc, 256–384 quads (~40–60 m), same sampler.
Show only then. Punch or raise versus the rings below it.

Pad / radar / contact stay on `BodyElevationSampler` + 24.835 m deck. After
the decal, `ResolvePadBodyFixedPosition` should sit on the bench without a
new formula.

### Tests

- Pad geodetic lat/lon unchanged.
- With a synthetic decal that raises only the mesh-longitude texel, pad
  radius follows that ground + 24.835 (extend
  `ResolvePad_stock_samples_height_at_mesh_longitude` if needed).

### Accept

Editor: pad on a **bench**, deck ~25 m up; radar `alt` ≈ 25. Climb to 30 km:
decal ring gone, detail/regional remain as the bands say. `dotnet test`
green. Sync plugins.

---

## Block 6 — Show/hide, altitude hysteresis, rebuild budget

**File:** `unity/…/BodyRenderer.cs`

### Build

Close + altitude bands: rings as specified. Soi / System: rings off, globe as
Block 2. Rebuild only on cell step, altitude step, or Inspector change.
Overlay may show a one-line "patch on/off" (and maybe N / altitude) if
`DebugOverlay` already has a spare slot — optional, do not invent a HUD.

### Accept

`M` / zoom out: no high-res island left in space. Zoom back to the pad:
rings return, no hitch every frame. Climbing through LKO does not flash
32-sub geometry. No new per-frame `Generate` in a profiler glance (user).

---

## Implementation notes

- Elevation lon is `ToElevationSpherical`, not `ToSpherical`.
- Camera altitude is sim metres, not display units. Factor cancels only if
  you convert correctly (`distance / Factor − radius`).
- Home-body space centre first; other `bpp = 2` sites share the catalog type
  but are not required for accept.
- If LE relief is inverted in Play, flip to BE in the unpacker and record
  which one won in the catalog comment. Ask before adding a third packing.
- If the first metres-knob seed is wildly off (pad buried or floating
  hundreds of metres), tune the knob, do not change `StockPadHeightAbovePlateauMetres`.
- Unity C# 9: no file-scoped namespaces, no `with` on structs, no raw strings.
- Prefer extending `BodyRenderer` over a new scene component unless parenting
  becomes unreadable.
- Extent / cutoff / quad-count seeds are Inspector fields. Changing a seed
  in Play may rebuild once; that is intended.

## Acceptance (plan-level)

- [x] Pad ground is a coastal bench, not a ramp to the mountain.
- [x] Nearby coastline matches the painted bays at ~km scale.
- [x] From LKO the focused globe is not a 32-sub polyhedron (64-sub mid band).
- [x] Ring density / extent follow altitude; rings hide at Soi / System / `M`.
- [x] Pad still stock lat/lon; deck ~25 m; radar agrees (unit-tested).
- [x] `dotnet test Periapsis.sln` green.
- [x] Surface mode, 013 Factor: untouched.
- [x] Stop before commit.
