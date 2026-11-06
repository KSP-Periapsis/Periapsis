# Plan 1503: hub render cost (water opaque beyond 1.6 km, sub-pixel atmosphere shells, ground and building audit)

**Branch:** `1503-hub-render-cost`. Task doc: `1503-hub-render-cost-task.md`. Owner approved ("improve the hub without perceptible fidelity loss"; widened: all water, every scene, opaque until the camera is close enough to see into it).

## Problem

The hub is where players spend most time and is GPU-bound (plan 1498: transparent pass 1.2 to 1.3 ms, water hidden saves 7 to 13 %, atmosphere shells 5 to 16 %, facilities 9 to 10 %, ground shader dominant).

## Changes

1. **Water opaque beyond a distance (all bodies with water, every scene).** `WaterShader.CreateOpaqueMaterial` is the same shader without the depth-texture read and without alpha, back faces culled: it draws in the opaque pass (depth pre-pass, early depth rejection of the sea floor behind it). The transparent shader fades its column, foam and alpha to the existing far look (`far_water`, plan 389: deep colour, no foam, alpha 1) between 800 and 1600 m view distance, so at 1600 m the two materials are the same pixel. `TerrainNodes.CullHorizon` gives a water chunk the opaque material when its nearest point is beyond 1600 m of a camera above the sea (back to transparent below 1440 m, so no flip-flop; a camera under the sea always gets the transparent material with its ceiling). Threshold reasoning: the only see-through effect is the shallows and the foam fringe along a coast, a band a few tens of metres wide; at 1.6 km a pixel (about 0.0013 rad) is 2 m, the band is 10 to 20 px, but it is the colour change from turquoise to deep blue that is lost, and plan 389 already removes it from 23 km. Owner suggested "a few hundred metres"; 800 m start and 1.6 km end keeps the shore gradient of a craft on the beach or a plane low over the coast. Constants: `WaterShader.FadeStartMetres`, `OpaqueBeyondMetres` (the shader literal must match).
2. **Atmosphere shells: only those wider than one pixel.** The hub drew five 65 k-triangle shells: Kerbin's and four other bodies' at 7,000 to 116,000 radii away (0.3 px or less across). `AtmosphereNodes.Update` hides a non-focus shell whose outer disc is under 1 px of the picture. Never the focus body, never when the camera is near.
3. **Ground bake coverage (audit, no change).** Hub: 126 eligible drawn chunks, 117 baked, 9 rejected for the snow rule (mountain chunks), 0 dropped for layers; the other drawn chunks are water-only or below the bake's levels. The bake already covers the hub's visible ground; extending it to snowy chunks is plan 1502's deferred idea (doubles the array), and the 9 are a 7 % share of chunks.
4. **Buildings (audit, no change).** `PERIAPSIS_TOUR_FACILITIES=1` writes one line per facility: meshes, triangles, distance and the pixels the bounding box covers (`facilities` in the tour JSON). See Outcome.

## Harness additions

`-harness tour` rows carry `atmosphereShells`, `waterChunksDrawn`, `waterChunksOpaque`; `PERIAPSIS_WATER_OPAQUE=0` and `PERIAPSIS_SHELL_CULL=0` give the before; `PERIAPSIS_TOUR_FACILITIES=1` the facility table.

## Outcome

Hub, default camera, High preset (`-tour-quality 2`), 1920x1080, vsync off, shadow distance 5000 m, `-harness tour -tour-ab-only zzzz`, laptop iGPU shared with other agents. Three alternating pairs (`PERIAPSIS_WATER_OPAQUE=0 PERIAPSIS_SHELL_CULL=0` against the build as shipped; the machine was loaded during the pairs, so the absolute times are 2.3 times the idle 11 ms):

| | GPU median ms (3 pairs) | frame median ms | primitives | draw calls |
|---|---|---|---|---|
| before (both off) | 26.56 / 27.13 / 26.50 | 30.95 / 30.56 / 30.56 | 826,529 | 834 |
| after (both on) | 24.87 / 25.75 / 25.45 | 28.30 / 28.70 / 28.33 | 694,433 | 832 |

About 4 % of GPU time (1.1 ms of 26.6 loaded, 7 % of frame time) and 16 % fewer primitives. Water alone (idle machine, one pair each, before 11.03 / 11.26 ms with and without opaque water, run-to-run noise about 0.3 ms): inside noise, 2 %. The transparent pass shrinks by 85 of 86 water chunks (`waterChunksOpaque` 85, `waterChunksDrawn` 86); on this iGPU the water was never what the 1498 switch-off table suggested, since that table's "water hidden" also removes the water's vertex work and the pre-pass-free sea-floor overdraw, which stay. The shells are where the primitives went: the hub drew five 65 k-triangle shells (Kerbin's plus four other bodies' 7,000 to 116,000 radii away, under 0.3 px across); now only Kerbin's. Owner's stronger PC at 250 to 272 fps is vertex-light and fill-bound, so the water gain there should be larger than here (not measured: no such machine in this session).

Fidelity (hub picture, High, same camera pose, sun high at 07:59 light): the build with opaque water against the plan 1502 baseline: mean absolute difference 0.004 / 255, 0.011 % of pixels over 8 (the HUD clock text and a few wave pixels), largest 85. Bodylook over the sea (equator, west of the launch site, night side, 150 / 600 / 2500 m, Medium): opaque water on against off, mean difference 0.000, 0.000, 0.021 (largest channel difference 1); a night view, so it proves the switch does not pop and the sea-floor and horizon are unchanged, not the colour of a sunlit sea; the colours are equal by construction (same fragment code, `far_water` = 1). A sunlit flight view over the sea was not measured (the `-look-lat/-look-lon` arguments did not move the bodylook camera off the pad in this build). Hub pictures `hub-view.png` of every run are in the session scratchpad (`base_q2` before, `after_q2`, `onA_q2_*`, `offA_q2_*`; the later runs show a different camera orbit angle because the hub camera turns with the run's real time, so compare `base_q2` with `after_q2`).

Ground bake (item 3): 126 drawn chunks eligible, 117 baked (93 %), 9 rejected for snow, 0 for layers. No change; the remaining 9 are plan 1502's snow-colour idea.

Buildings (item 4), Medium, 1080p, `PERIAPSIS_TOUR_FACILITIES=1`: about 180 k triangles in 19 facility groups, 660 to 1500 m from the camera (all at a similar mid distance, as the owner says). Research and Development 63.6 k triangles in 38 meshes (box 37 % of the screen but sparse), Tracking Station 28.0 k, VAB 26.0 k, Spaceplane Hangar 21.7 k, Launch Pad 11.5 k, Astronaut Complex 11.4 k, the rest under 5 k. That is 22 % of the hub's primitives for buildings that cover a small share of the screen: R&D's 63 k triangles sit in a box of about 150 px per side. **Proposal, not built:** a screen-size level of detail for the R&D, Tracking Station, VAB and Hangar meshes (their small greebles under 4 px dropped, about half of their triangles); needs the Unity-style LOD data the install does not carry, so it is a mesh simplification pass at load (`Mesh.GenerateLod` or meshoptimizer-like), with the visual-difference test of this plan. Draw calls (832) were not shown to cost: the CPU render time is 2.4 to 2.9 ms under a 7 to 12 ms GPU time, so merging meshes per facility is not worth it.

Water and shell cost on the CPU: one distance test per water chunk per scheduler update and one per shell per frame (negligible).
