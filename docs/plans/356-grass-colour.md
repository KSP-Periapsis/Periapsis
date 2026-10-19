# 356-grass-colour.md: the home planet's terrain grass matches the space-centre grass (Godot head, shared `data/`)

**Status:** DONE for the grass (2026-10-19). Branch `356-grass-colour`. The shadow-line item the coordinator added is **not fixed**, see the end.

## Goal (owner)

The terrain's grass was a saturated bright blue-green beside the duller olive grass of the space-centre ground (the facility ground splat beside the runway). Make the terrain's grass family read the same olive, in hue, saturation and brightness, keeping its variation.

## Measurement (harness `grasscolour`, new, `LookCheck`)

Each view is rendered with the site shown and hidden, same sun and sky. Pixels of the site's grass (green by the `grass` ratio test, and changing when the site is hidden) are read in both pictures: the splat grass, the terrain under it at the same pixels, and every green pixel of the terrain-only picture. Mean sRGB (r, g, b), `-site runway`, 1600x900, default settings:

| View | Site grass | Terrain same spot, before | Terrain same spot, after |
|---|---|---|---|
| edge (2.5 m, beside the runway) | 0.200, 0.254, 0.041 | 0.202, 0.367, 0.181 | 0.196, 0.250, 0.054 |
| mid (120 m up) | 0.202, 0.256, 0.046 | 0.228, 0.380, 0.214 | 0.219, 0.269, 0.120 |
| 2 km | 0.189, 0.236, 0.018 | 0.283, 0.417, 0.269 | 0.278, 0.320, 0.204 |

Hue (edge): site 75 degrees, terrain before 112 (blue-green), after about 78. Edge luminance (linear): site 0.0565, terrain 0.0990 before, 0.0575 after. The mid and 2 km terrain rows include plan 351's distance haze, which the site's meshes do not get, so they stay lighter and bluer; the edge view (no haze) is the comparison. Other facility-side views agree with the edge.

## Change

`BiomeSurfaceRules`: the Grasslands soil (linear) 0.075, 0.215, 0.040 became 0.0654, 0.0870, 0.004. `TerrainShadingRules.FamilyColour[0]` (the grass family where no biome applies) the same. Method: the lit ratio target over current per channel (0.89, 0.88, 0.33 after a first pass) applied to the soil. The soil image is 8-bit, so blue cannot go below about 0.0046; the remaining blue excess is 0.02 sRGB. The shader's patch variation (warm and cool grass multipliers, ground noise, detail) is untouched, so the grass still varies around the new mean.

Other families checked: Highlands soil 0.165, 0.150, 0.070 (sat 0.58 linear) and Tundra 0.2, 0.2, 0.13 are already drab; the space-centre Shores override blends the new olive into the sand. A picture at 1.5 km west of the space centre shows natural olive grass.

## Tests

`TerrainShadingRulesTests.GrasslandGround_Plan356_IsOliveNotNeon` (hue 65 to 90 degrees, red to green 0.55 to 0.9). Full `dotnet test Periapsis.sln` in the merge report. Harness: `-harness grasscolour -site runway -craft <Aeris 4A>`; new `-shadow-level 0..3` argument (applies a shadow profile to a harness run).

## Item 2 from the owner (dark line across mountains that moves with the camera): NOT fixed

Owner confirmed it vanishes with shadows off, so it is a shadow artefact. Finding: the default shadow level is Low (`GraphicsSettings.DefaultShadowQuality`): two cascades, a 1024 map, hard, 3000 m. `SunLight.ApplyShadowDistance` puts the split at 60 m, so the second cascade covers 60 to 3000 m on 1024 texels (about 3 m a texel) behind a hard boundary with blending only over a thin band; that is the likely line and the darker ground beyond it (coarse self-shadowing at a low sun). I could not reproduce it: bodylook views of the mountains west of the space centre (elevation-map longitude 169) with `-shadow-level 0` and `1` came out pixel-identical (the camera faces the sun side, so the slopes seen are in their own shade). Not changed, to avoid an unmeasured trade against the rover-shadow resolution of plan 329. Next step: a camera facing away from the sun over a slope, level 1 against 0 and 3, then a geometric split for two cascades.
