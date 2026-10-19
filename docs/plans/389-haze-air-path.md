# 389-haze-air-path: haze from the air along the view ray, visible from space; no cyan coast line; softer sun glint (Godot head, shared `sim/Presentation`)

**Status:** DONE (2026-10-19). Branch `389-haze-air-path`.

## Goal (owner)

1. From about 60 km up the planet lost all its haze and went fully clear. Plan 379 faded the drawn opacity by the *camera's* altitude (17.5 to 70 km), which is wrong from outside the air: a view ray down to the ground still crosses the whole column. Compute the haze from the air the ray actually crosses.
2. Extra items from the owner during the task: a thin cyan line along every coast from orbit (and the coast looking jagged); the sun's reflection on the ocean is a mirror, not a glint.

## Change

1. **Haze from the air path** (`AerialPerspectiveRules.AirPathOpticalDepth`, shared; `HazeShader` GLSL twin `haze_tau_for`). Camera at altitude `a` over a body of radius `R` with air to height `T`; the ray is clipped to the shell (radius `R+T`: from outside it starts where it enters the shell, inside it starts at the camera; it ends at the surface point or where it leaves the shell, whichever is first), cut into 8 segments, and in each the height is taken as linear so the integral of `exp(-h/H)` is closed form (one `exp` per node). Heights are computed as `a + (r^2 - rc^2)/(r + rc)` (no cancellation between huge squares; checked in float32 at 600 km radius). Extinction = optical depth x `k0` (sea-level extinction x the body's density scale), opacity = `min(1 - exp(-tau), 0.7) * Strength` (2/3, the same constant as plan 379). The altitude fade on the opacity is gone: `SpaceFade` and `Weight` were removed, `SpaceFraction` remains and only blends the haze *colour*.
2. **Colour.** On the ground the sky colour toward the horizon the camera faces (as before: it follows the sun). From space (blend by `SpaceFraction`, camera height 17.5 to 70 km) a noon sky colour (sun at the camera's zenith, so it does not depend on the facing), multiplied per pixel by a twilight factor of the sun against the *surface point's* local up, so the night side of the planet does not glow.
3. **One function everywhere.** Terrain and water read the globals (`haze_a`, `haze_b`, `haze_up`, `haze_sun`, `haze_col`) for the camera's body; every far globe has its own `hz_*` uniforms (`GlobeShader` uses `HazeShader.GlobeChunk`), set each frame by `AtmosphereNodes.Update` for every body with air from where the camera is, so another body's globe gets its own atmosphere's haze when seen from space and an airless body gets none. The old `haze_on` switch and `BodyNodes.SetHazeBody` are removed.
4. **Rim.** The sky shell (plans 283/305) already draws the bright limb from space; the haze adds the soft milky tint toward the limb under it (long oblique path, ceiling 0.47) and a thin tint straight down (vertical column about 13 %).
5. **Cyan coast line.** The line was not a chunk or range edge: at orbital distances the sea-level water chunks draw over sea floor that ends in the colour map's coast ring, seen through the last few per cent of the water's alpha, and the half-shallow colour of the water at the shore edge read as one pixel of turquoise. `WaterShader`: by the pixel footprint (4 m whole, 30 m gone) the water is read as deep (`seen_column`), foam is dropped and the water is opaque. The home body's colour map (terrain far colour and globe) also carries a one-texel cyan outline: `GlobeShader.DeOutlineChunk` (`map_deoutline`, the least cyan of the pixel and two rings of four neighbours) is applied to the home body's map in the globe and in the terrain beyond its ground-noise distance. Close up (footprint under 4 m) nothing changes.
6. **Sun glint.** `WaterShader`: roughness 0.06 close to 0.42 from 300 m to 25 km of view distance, plus up to 0.2 at grazing angles, and the specular strength falls to a quarter with the rougher lobe (a wide soft patch, not a blown-out disc); the wave normals give the close-up sparkle as before. The home body's globe ocean (water where the map is blue over red and green) gets a Blinn-Phong glint of the same far roughness (0.42, strength 0.12, haze-faded), so the globe agrees with the water shader beyond the terrain.
7. Harness knob `PERIAPSIS_NO_WATER=1` (terrain chunks do not add their water), used to find the coast line.

## Map view

Decision: **no limb in the map view in this plan.** The map draws its own sphere meshes with the plain standard material (`MapView`), not the globe shader, so none of this reaches it; `AtmosphereNodes.MapViewActive` still zeroes the flight haze globals while it is open. A subtle limb is cheap to add later (a second instance of the shell mesh with the existing shell material, parented to each map body root with a child scale of `2 * outer/radius`, on the map layer, fed the map camera and sun) but needs its own look-checks of the map at many scales, which this plan did not do.

## Not done

The coast looks polygonal from orbit where the terrain chunks are coarse (straight chords at the sea-level crossing of the coarse mesh) and the light-blue patch of coarse terrain between water and land stays visible; a soft land-water blend from the height near sea level needs per-vertex shore distance in the chunk mesh and was left.

## Tests

`AerialPerspectiveRules389Tests` (Sim, 4): agrees with the flat formula on the ground; straight down from space is the whole column and independent of height; rays that miss or leave the shell have none; the limb is thicker than nadir; a climb from 10 m to 800 km looking at ground 40 km away has no step over 3 % per 2 % of height and never clears. 351 and 379 tests updated.

## Outcome

Pictures (scratchpad `s389/`): `before-sheet.png`, `after-sheet.png` (0, 10, 35, 60, 80, 150, 500 km), `coast-before|coast8` (90 km coast), `glint-{30m,10000m,90000m,300000m}.png` (left before, right after). Luminance (mean of the lower 40 % of frame, looking at ground 40 km along; scratchpad `curve-*`), before / after: 10 m 0.352/0.352, 5 km 0.376/0.377, 20 km 0.350/0.348, 35 km 0.309/0.334, 50 km 0.254/0.323, 70 km 0.201/0.305, 100 km 0.177/0.271, 150 km 0.153/0.245, 300 km 0.142/0.191. The old curve fell to 0.15 by 110 km; the new one falls smoothly and stays high; no step at the terrain-to-globe hand-over (100 to 110 km: 0.271 to 0.263). From the ground (10 m to 20 km) the two agree within 0.002.
Cost at Medium, hub, 1920x1200, alternating A/B four rounds: haze off is 0.94 of the GPU time with this plan (plan 351 measured 0.967; before-this-plan rerun 1.00 within noise): the air-path loop costs about 6 % of the frame at the hub, about 3 points more than before.
