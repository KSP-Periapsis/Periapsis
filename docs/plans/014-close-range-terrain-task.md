# 014 — Close-range terrain — Task

Read [`docs/plans/014-close-range-terrain.md`](014-close-range-terrain.md) first.

**Standing rules.** Zero `UnityEngine` in `sim/` and `data/`. Unity scripts are
C# 9. Stop before commit. `dotnet test Periapsis.sln` after `data/`/`sim/`;
`unity/sync-plugins.ps1` before Play. No trademarks in new prose or identifiers
(`docs/06-terminology.md`); quote data literals (`ksc_decal_heightMap`,
`kerbin_height_new`) as data.

**Do not.** Raise `quadsphereSubdivisions`. Change the Mitchell–Netravali
B=1 / C=0 kernel. Touch Surface mode. Add a second camera or scene. Build
planet-wide PQS / 006 Milestone 3. Invent a second height reader in Unity.
Cite a decal texel→metres rule as decoded. Decompile anything.

**Read first.** The plan; `docs/14-planetary-scene-data.md` §7.13–§7.14.6;
`docs/17-ksc-facility-data.md` §3.3; `data/Geometry/Quadsphere.cs` (do **not**
copy unique-vert emission); `data/Scene/BodyElevationSampler.cs`,
`BodyHeightMapCatalog.cs`, `SceneMapAsset.cs`; `sim/Frames/BodyFixedFrame.cs`
(`ToElevationSpherical`); `sim/Bodies/SurfaceQuery.cs`;
`unity/…/BodyRenderer.cs` (`TryGenerateQuadsphereMesh`, `TryPlaceOnBody`);
`unity/…/QuadsphereMeshBuilder.cs`; `unity/…/BodyHeightMapLoader.cs`.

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

## Block 2 — Regional ring on the focused body

**Files:** `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`,
mesh upload helper (reuse `QuadsphereMeshBuilder` only if it can take a
shared-vert mesh; otherwise a small sibling builder — Unity C# 9)

### Build

When the focused body is at Close tier, build one regional `SurfacePatch`
(~40–80 km half-extent, spacing ≤ 1 km) centred on the focused craft's
elevation lat/lon (pad when landed). Parent to the body's **spin** transform.
Sample via `BodyElevationSampler.TryGetElevationMetres` using elevation
longitude (`ToElevationSpherical`).

Hide or undislodge the 32-sub globe under that disc so it cannot poke
through. Do not regenerate every frame: quantise the centre to a cell and
rebuild only when the cell changes (or on first Close).

Hide the ring at Soi / System.

### Accept

Editor (user): from the pad, the nearby coastline is no longer 30 km chords.
Orbit / `M`: ring gone. `dotnet test` still green. Sync plugins.

---

## Block 3 — Launch-site decal catalog + 16-bit sample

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
once Block 4 exists; if you Play after this block alone, the *globe* will not
show it — that is expected.

---

## Block 4 — Decal ring + pad height

**Files:** `unity/…/BodyRenderer.cs`,
`sim/Presentation/DemoFreePlaySession.cs` only if pad resolve needs to keep
using the (now richer) sampler — it already should.

### Build

Second `SurfacePatch` over the decal disc, spacing ≤ 100 m, same sampler.
Show only when the centre is inside a decal (or within a small margin).
Punch or raise so it does not z-fight the regional ring.

Pad / radar / contact stay on `BodyElevationSampler` + 24.835 m deck. After
the decal, `ResolvePadBodyFixedPosition` should sit on the bench without a
new formula.

### Tests

- Pad geodetic lat/lon unchanged.
- With a synthetic decal that raises only the mesh-longitude texel, pad
  radius follows that ground + 24.835 (extend
  `ResolvePad_stock_samples_height_at_mesh_longitude` if needed).

### Accept

Editor: pad on a **bench**, deck ~25 m up; radar `alt` ≈ 25. `dotnet test`
green. Sync plugins.

---

## Block 5 — Show/hide and rebuild budget

**File:** `unity/…/BodyRenderer.cs`

### Build

Close: rings on. Soi / System: rings off, globe as today. Rebuild only on
cell step or Inspector change. Overlay may show a one-line "patch on/off"
if `DebugOverlay` already has a spare slot — optional, do not invent a HUD.

### Accept

`M` / zoom out: no high-res island left in space. Zoom back to the pad:
rings return, no hitch every frame. No new per-frame `Generate` in a
profiler glance (user).

---

## Implementation notes

- Elevation lon is `ToElevationSpherical`, not `ToSpherical`.
- Home-body space centre first; other `bpp = 2` sites share the catalog type
  but are not required for accept.
- If LE relief is inverted in Play, flip to BE in the unpacker and record
  which one won in the catalog comment. Ask before adding a third packing.
- If the first metres-knob seed is wildly off (pad buried or floating
  hundreds of metres), tune the knob, do not change `StockPadHeightAbovePlateauMetres`.
- Unity C# 9: no file-scoped namespaces, no `with` on structs, no raw strings.
- Prefer extending `BodyRenderer` over a new scene component unless parenting
  becomes unreadable.

## Acceptance (plan-level)

- [ ] Pad ground is a coastal bench, not a ramp to the mountain.
- [ ] Nearby coastline matches the painted bays at ~km scale.
- [ ] Rings hide at Soi / System / `M`.
- [ ] Pad still stock lat/lon; deck ~25 m; radar agrees.
- [ ] `dotnet test Periapsis.sln` green.
- [ ] Surface mode, 013 Factor, globe subdivision: untouched.
- [ ] Stop before commit.
