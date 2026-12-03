# 1675: the visual mod's clouds show over the sea, not only over land

**Branch:** `experimental-native-modssupport` only (never main). **Fixes:** nothing in known-bugs (owner report, 2026-11-14). Adds the known-bugs
entry "About 40 fps in the map view on a suborbital flight with the mods installed" (owner report, not worked on).

## Problem
Owner, playing this branch with the visual enhancements mod: on the home body at about 40 km during an ascent, the cloud layer showed only above
land; above the sea there were no clouds, with a sharp edge along every coast.

## Provenance
Our own shaders and harness pictures. No decompiled source, no mod DLL opened.

## Cause [C]
Plan 1503's "opaque" far-water material (`WaterShader.CreateOpaqueMaterial`) is the transparent water shader with its alpha write replaced, but the
under-sea ceiling branch kept `ALPHA = 0.88;`. Godot puts any material whose code writes `ALPHA` in the transparent pass, so every sea chunk was
still transparent. The cloud shells (plan 1650) are transparent too and write no depth; transparent objects are sorted back to front by their
centres, and a shell's centre is the body's, behind every sea chunk, so the sea was drawn after the clouds and over them. Land is opaque and was
drawn before them, so clouds showed there.

## Change
`WaterShader.OpaqueCode` also removes `ALPHA = 0.88;` (the branch never runs there: back faces are culled and the camera is above the sea). The far
sea is now really opaque (depth pre-pass, drawn before every transparent shell), which is what plan 1503 meant it to be. The near sea (within
1,600 m of the camera, transparent) is unchanged; from there a cloud shell 4 km up is never between the camera and that water.

## Outcome (2026-11-14)
- **Harness `atmosphere -site pad -sun-elevation 70`** (corpus copy `C:/tmp/mc1675`: the install plus the visual mod, its config pack and the
  patcher). Before: at 40 km and 20 km looking down, clouds over the land and none over the sea, edged by the coast. After: the cloud layer
  continues over the sea. 5 km, the 15 m pad views and the limb from 2.2 radii look as before (the limb already showed clouds over the sea, the
  far globe there is opaque). The grey patch through the clouds at 40 km in both pictures is the high ground west of the pad, above the 4 km layer.
- Tests and builds: see the task doc.
- Not done: no in-flight ascent replay; the 40 fps map-view report is only recorded (known-bugs).

## Second slice: detail textures (owner report, 2026-11-14: clouds and night lights look very low resolution)
- **Cause [C].** The mod lays a small tiling detail texture over each coarse map, and we read only the coarse map. Every cloud layer of the corpus
  names `_DetailTex` (1024 square, DXT5), `_DetailScale` (home 30, the others 20 or 120) and `_DetailDist` 2E-06 (in `settings` or in
  `layer2D { macroCloudMaterial }`); the night lights name `_CityLightOverlayDetailTex` and `_CityDarkOverlayDetailTex` (512 square). The coarse
  maps are baked to 2,048 x 1,024 (about 10 km a texel on the home body), and the sources hold more (the home cloud halves are 2,048 square each,
  about 8,192 texels round the equator).
- **Change.** `BodyCloudLayer` carries `Detail`, `DetailScale`, `DetailDistancePerMetre`; `BodyCityLights` carries `LightDetail` (read as stored,
  cached per install and path). `BodyOverlayNodes`: the detail is sampled by projecting the shell's direction on its cube face, `DetailScale` repeats a
  face, multiplied into the cloud colour and coverage and faded out linearly with view distance (gone at 1 / `_DetailDist` = 500 km) [H: the keys'
  meaning from their names, the blend not checked against the mod]. Lights: the brightest channel of the light detail (mean 0.43) times 2 inside the
  mask, one tile per 8 km of ground [H: the config gives no scale], the same fade. The dark day-side detail is not drawn.
- **Measured.** `EveOverlayTests.The_stock_config_pack_gives_every_layer`: 9 of 9 layers carry a detail (scales and fade as above), the lights' detail is read.
  Pictures: from the pad looking up the cloud deck now has streaks and breaks where it was one smooth blur; at 20 to 40 km the deck is more broken.
  The night lights change little: from 70 km the detail is 14 % faded and the blocks of the coarse mask still dominate; from orbit (1,300 km) the
  detail is fully faded by design. Lights still fade out below 30 km (plan 1650's near fade).
- **Next, not done.** A sharper night-light mask (bake the cube at 4,096 or sample the cube faces in the shader instead of an equirect bake; memory
  cost about 43 MB a layer at 4,096) and the same for the clouds; the mod's UV-noise texture; the dark day-side detail.
