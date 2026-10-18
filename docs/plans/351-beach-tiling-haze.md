# 351-beach-tiling-haze.md: shoreline sand, no visible ground tiling, atmospheric distance haze (Godot head, shared `data/` and `sim/`)

**Status:** DONE (2026-10-18). Branch `351-beach-tiling-haze`.

## Goal (owner, three items)

1. Plan 349's space-centre grass override took the sand off the beach there. Keep the grass on the land, but draw a sand band at the actual shoreline everywhere, driven by height over the sea and slope, not by the biome.
2. Ground seen from a distance shows the same pattern repeating: find the tiling layer and break it up.
3. The air should not be fully transparent: distance haze driven by the atmosphere (density by altitude and body, tinted by the sky and the sun angle, none on airless bodies, fading toward space), within the Medium budget.

## Diagnosis and change

**1. Sand.** The biome images replace the slope/height family weights (strength 1) and the space centre's override calls the coast Grasslands, so grass ran to the water. `TerrainShadingRules.ShoreSand(elevation, cosSlope, wobble)` (shared, tested, the shader does the same arithmetic): whole up to 4 m over sea level, gone by 8 m, the edges moved by up to 1.5 m of noise, only on ground flatter than 26 degrees (whole under 10): cliffs stay rock. Applied in `TerrainShader` after the biome step on the home body, with its own sand colour (the Shores soil), so the biome cannot remove it.

**2. Tiling.** Two layers repeated: (a) the ground noise was periodic over 4,096 m (its six coarsest octaves, 1,024 to 128 m cells, were the visible blotches repeating every 4 km); (b) the install detail textures tile at 16 m and 256 m. Changes: the coarse octaves are now non-periodic lattices of the body-fixed position (from the map UV), six of them (6 km down to 128 m), each on its own rotated and offset copy; the fine octaves stay periodic (64 to 8 m grain) but their strength follows a slow non-periodic field; both detail layers are strength-modulated by a 700 m non-periodic noise (mean 1); the coarse detail layer fades by 300 to 3,500 m (was 500 to 6,000).

**3. Haze.** `sim/Presentation/AerialPerspectiveRules` (shared): extinction `k0 exp(-h/H)`, `k0` 2.6e-5 per metre times the body's density scale, `H` the body's scale height, closed-form optical depth of a straight ray, opacity capped at 0.85, faded out between half the air's depth and its top, nothing without air. Godot: `HazeShader` holds three global shader parameters, `AtmosphereNodes.UpdateHaze` sets them each frame for the focus body (haze colour = the sky colour toward the true horizon the camera faces, so it follows the sun), and the terrain and water shaders replace `colour` by `colour * (1 - haze)` plus the haze colour as emission, after lighting. Chosen over Godot's scene fog because that is one value per frame and cannot follow height along a view ray. Buildings and craft are not hazed (within a few km, a few per cent).

## Tests

`ShoreSand351Tests` (Data), `AerialPerspectiveRules351Tests` (Sim), harness `bodylook` (new `-look-pitches`), `hub`, `tour` for the frame cost. Results in the Outcome below.

## Outcome

Pictures (scratchpad `s351/`): `before-hub/hub-overview.png` vs `after-hub4/hub-overview.png`; `before-look/` vs `after-look/` (`look-5-far-<h>m`: 30 m, 2, 10, 40 km looking toward the horizon) and `after-look2/` (`look-5-down-<h>m`, 300 m beach view). Haze maximum opacity was lowered to 0.7 after the 40 km picture looked milky at 0.85.
- Sand: a pale beach line now follows the space-centre coast (it was grass to the water).
- Tiling: the hub's 4 km repeating blotches are gone by eye; a high-pass autocorrelation of the pictures was not conclusive (perspective and haze change the images), so this item is judged by eye.
- Haze: a 10 km level view is 23 % covered, 40 km 65 % (cap 0.7); from 40 km the ocean near the limb takes the limb's colour. Frame cost, hub at Medium, 1920x1200, alternating A/B: haze off is 0.967 of the GPU time (haze costs about 3.4 %); whole run 47.8 fps with the machine shared (plan 345 measured 54 on a quiet GPU). The ground-noise rewrite (6 non-periodic plus 4 periodic octaves, was 8) was not A/B-measured separately.
- Tests: `ShoreSand351Tests` (5), `AerialPerspectiveRules351Tests` (6); full `dotnet test`: Data 1177 of 1177, Sim 3152 of 3152 after fixing one assertion of mine (3151 plus the fixed one rerun).

Limits: buildings and craft are not hazed; the hub's saves folder must be fresh for the `hub` scenario (a leftover game from an earlier run made it time out).
