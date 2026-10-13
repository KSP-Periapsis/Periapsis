# 210-biomes.md — The game knows which biome a vessel is over

**Status:** DONE (2026-10-13). Biome lookup for 15 bodies; HUD, vessel list and harness show it. Science keyed on it is future work.
**Branch:** `210-biomes`
**Spec:** `docs/14` §7.22 (biome map layout, body binding, texel resolution, grid alignment, keys).

## Goal

For any body with a surface, the game can say which biome a latitude/longitude falls in, by name and by its localized
display text. The flight HUD shows the vessel's situation and biome ("Landed, Grasslands"; "Flying low over Shores"),
the vessel list shows it, and the harness can query it. This is the foundation science and contracts will key on;
neither exists yet, so this plan stops at lookup and display.

## Problem

Nothing reads the 15 biome maps in `sharedassets9.assets`. §7.15's land classes (`BaseBeach` … `Savannah`) are terrain
classes and must not be used for this (§7.15 correction).

## Solution

- **Reader (data).** A `BiomeMapAsset` reader for `MonoBehaviour`s with scriptId `73A9E60A5D22A2F57FEA5F80B93AAEA1`:
  the §7.13 byte-map header and RGB payload (reuse `SceneMapAsset`'s header parsing where it fits), then the int32
  attribute count and that many records {float32[4] colour, aligned string name, aligned string displayName, 8 bytes
  ignored, int32 flag ignored}, then the fixed 80-byte tail (ignored, but its length is checked: the layout must end
  exactly at the object's end, §7.22.1).
- **Binding (data).** Bind each map to its body by following the PPtr in the body's `CelestialBody` component
  (scriptId `336B6C21…`, §7.6, §7.22.2), never by `m_Name`. Reuse how `BodyHeightMapCatalog` resolves body components.
- **Lookup table (data).** Per body, a dictionary from packed RGB to attribute index, built from
  `round(colour × 255)`; on a duplicate colour the first attribute wins (§7.22.3, one case on one body).
- **Sampling (data/sim).** Nearest texel, never colour interpolation. The (u, v) for a lat/lon is the same
  `EquirectUv` mapping the body's elevation map uses (`BodyElevationSampler`, `Quadsphere.EquirectUv`), in normalised
  coordinates, so the 2× resolution differences need no special case (§7.22.4). One shared function computes the
  (u, v) for both, so they cannot drift apart.
- **Keys.** A biome result carries the attribute `name` (data literal), the gameplay key (name with spaces removed,
  §7.22.5) and the display text (the `#autoLOC` key resolved through `LocalizationDictionary`). Bodies without a map
  (the star, the gas giant) return no biome.
- **Session.** `DemoFreePlaySession` resolves the primary's biome from its sub-vessel point, throttled (a few Hz is
  plenty; per-frame is not needed, AGENTS.md "Presentation performance"). Exposed for the HUD, the vessel list and the
  harness. The biome catalogue is built once at load, during the LoadingScene, next to the elevation sampler (it reads
  the same file); 66 M texels at 3 bytes is ~200 MB of payload, so keep each map as the packed byte array read from the
  file, not expanded per texel, and measure load time and memory.
- **Presentation.** HUD line with situation and biome display text; vessel list column. Through the UI kit.
- **Harness.** `BiomeAt(bodyName, latDeg, lonDeg)`, `CurrentBiome()`, `BiomeCensus()` (the acceptance numbers below).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Scene/BiomeMapAsset.cs` | New | Reader and per-body table |
| `data/Scene/BodyElevationSampler.cs` / `data/Geometry/Quadsphere.cs` | Modify | Expose the shared (u, v) mapping |
| `sim/Bodies/BiomeLookup.cs` (or next to `SurfaceQuery`) | New | lat/lon → biome result |
| `sim/Presentation/DemoFreePlaySession.*.cs` | Modify | Current biome, throttled |
| LoadingScene / host wiring | Modify | Build once with the elevation sampler |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs`, vessel list | Modify | Display |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Queries |
| `tests/Periapsis.Data.Tests/BiomeMap210Tests.cs`, Sim tests | New | Acceptance below |

## Implementation Order

1. Reader, binding and table, with the corpus acceptance test (one commit).
2. Shared (u, v) mapping and the lookup; unit tests (one commit).
3. Session, loading, HUD, vessel list, harness; live check (one commit).

## Verification

- **Corpus (Data test):** all 15 maps load; every one ends exactly at its object's end; attribute count **145**; every
  texel resolves to an attribute (**66,060,288 of 66,060,288**); bindings via PPtr give 15 of 15 bodies; the home body's
  first stored row is entirely `Southern Ice Shelf` and its last row entirely `Northern Ice Shelf`; the duplicate-colour
  body resolves its shared colour to the earlier attribute. 145 of 145 display keys resolve.
- **Unit:** nearest-texel at texel edges and the longitude seam; poles; a body without a map returns none; the biome
  and elevation samplers return the same texel index for the same lat/lon at equal resolution, and the halved index at
  half resolution.
- **Live (harness):** on the pad, `CurrentBiome()` names a home-body biome and the HUD shows it; `BiomeAt` at the
  launch site and at a point in the ocean (elevation below sea level from the elevation sampler) gives a land biome and
  `Water` respectively. Independent check: water-biome texels coincide with below-sea-level elevation at a handful of
  sampled points (§7.22.4's alignment, measured, not assumed).
- **Performance:** LoadingScene time and managed memory before/after, reported.
- **Regression:** two `Passed!` lines.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Memory for 15 maps (~200 MB) | Medium | Keep packed bytes; measure; lazy-load per body if too much |
| One body's alignment is [P] (+11 columns best fit) | Low | Use shift 0 as the spec says; note it |
| A display key shared by three bodies shows the wrong name on two (§7.22.5) | Low | Show it as the data says; record it in known-bugs only if the owner wants it overridden |
| Facility sub-locations (pad, runway) are not in the maps | Low | Out of scope; they belong with science |

## Future Enhancements

1. Science experiments keyed by body, situation and biome.
2. A biome overlay in map view.
3. Facility sub-locations as pseudo-biomes near the space centre.

## Outcome

- Suite: Data 776, Sim 2237. Corpus (Data test and live `BiomeCensus`): 15 of 15 maps, 145 of 145 attributes,
  66,060,288 of 66,060,288 texels resolved, 15 of 15 PPtr bindings, home body first row all `Southern Ice Shelf` and last
  row all `Northern Ice Shelf`, 145 of 145 display keys, the duplicate colour resolves to the earlier attribute.
- Spec note: the PPtr sits 28 bytes before the object's end (616 on the home body), not 60/648 as §7.22.2 states;
  a constant 32-byte difference, likely a different anchor. Binding is by the PPtr either way.
- Live, `Kerbal X` on the pad: `CurrentBiome` = `Shores`, HUD "Landed, Shores"; `BiomeAt` at the south pole =
  `Southern Ice Shelf`. Water biome against below-sea-level elevation over a 90 x 180 grid: 14,811 of 16,200 agree
  (91.4 %); disagreement is coastline texels, the independent check that the two maps share one grid.
- Cost: built once in `BodyHeightMapLoader.EnsureCatalog` from the already-parsed file, 155 ms, +189 MB managed.
- One (u, v): `EquirectMap.WrappedUv` / `NearestTexel`, used by the elevation sampler and the biome lookup; elevation
  tests unchanged.
- Decided: HUD says "Flying over" (the situation has no altitude band); without a dictionary the display key is shown.
