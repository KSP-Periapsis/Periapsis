# 182-tarmac-tint.md — Space-centre asphalt rendered as grass

**Status:** DONE (2026-10-12). `GroundSplat` applies the material's `_Color` to grass only; paved areas render as asphalt.
**Branch:** `182-tarmac-tint`
**Fixes:** known-bugs "Launchpad ground size/user tweak reads asphalt as grass".

## Diagnosis (live, MCP)

- The blend masks are correct. Read back from the GPU, every ground mask is a two-tone site plan with R = G = B and
  almost no mid values (launchpad `mask` 4096²: 8.35 M dark, 8.27 M light texels). White marks the pad and roads,
  matching the shader's polarity. Identical channels are why plan 036f's R→G switch changed nothing.
- The tint was the fault. Every ground material carries `_Color` ≈ (0.640, 0.728, 0.171) alongside `_GrassColor` and
  `_TarmacColor` (1, 1, 1). The shader multiplied `_Color` over the whole albedo, so the grey asphalt
  (`ksc_exterior_terrain_asphalt`) came out olive, close to the grass.

## Fix

`unity/Assets/Periapsis/Shaders/GroundSplat.shader`, both passes (ForwardBase, ForwardAdd): `_Color` now multiplies
the grass term only. That `_Color` is a terrain (grass) tint is `[H]`; it is the reading under which both layers look
like what their textures are.

## Verification

Pad at day (UT 10,868 s), screenshot before and after: roads and the pad apron went from light olive to grey asphalt,
and the grass is unchanged. Not checked: other sites at a low sun angle.
