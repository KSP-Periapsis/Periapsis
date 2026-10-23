# 538 - The building's floor shadow is the craft's, not a fixture row's

**Problem (owner, 2026-10-23).** "The shadow on the ground in the VAB includes the light fixture, which is illogical as that should be the one lighting up the area." The assembly building's floor showed broad, regular stripes across the whole hall under the key light.

**Diagnosis.** The room is seven batched meshes (hall shell with its fixtures, floor slabs, props, decals), so a fixture cannot be switched to `CastShadow` off on its own (a mesh whose bounds hold the key light is the whole hall, 60 m wide), and a ray test from the key light to the floor (`TriangleMesh.IntersectSegment`, every face, 29 x 29 rays) finds nothing between them. A bisection with `CastShadow` off on groups of room meshes showed the stripes need none of the groups alone and none at all with all of them off; changing the key lights' `ShadowBias` from 0.04 to 0.5 removes them, and a normal bias of 3 at 0.04 does not. They are the room's own coplanar layers (floor slab, decals, rails within a few centimetres) shadowing one another at the key lights' bias. What stays at 0.5 is the craft's, the towers' and the props' shadows.

**Fix.** `EditorInterior.KeyShadowBias = 0.5` for the key lights (`ApplyShadows`; it was 0.04). The craft's own self-shadow is of parts a metre or more apart and is kept.

**Harness.** `editor-light` takes a top-down floor view of each building (`editor-light-<vab|sph>-floor.png`, and the same with the key shadows off, `-floor-noshadow.png`) and checks every key light has the bias. `ShadowPixelsMin` goes from 1 % to 0.5 %: the assembly building's side view differed by 0.64 to 0.91 % once the stripes (which counted toward it) were gone.

**Tried and dropped.** Keeping the oblique key below the bearing lamp, and a search for a place from which a grid of rays reaches the floor clear: neither changed the assembly building's stripes, and in the hangar the search lowered the key to 22 m and the craft's lit-to-shaded contrast fell to 0.31 (the check wants 0.38).

**Follow-up (owner, 2026-10-23): the hexagon on the grass.** Looking through the assembly building's big door, the grass outside carried a large hexagonal shadow, the lamp fixture's. The grass is the room's `VAB_lev1_groundPlane` mesh, lit by the key lights, so the fixture shadowed it. `EditorInterior.DisableReceivingShadows` copies the surface materials of any room mesh named for a ground plane with shadow receiving off (`DisableReceiveShadows` on a standard material, `shadows_disabled` in a shader's render modes); the grass keeps the key light's light. (Tried first: a separate exterior layer the key lights do not reach. The grass went dark: the other lights barely reach it, and an extra unshadowed directional light did not bring it back.) The hangar has no outside ground in view. The harness takes `editor-light-<vab|sph>-door.png` and checks the assembly building's ground is switched.

## Outcome

`-harness editor-light` at normal quality (`PERIAPSIS_QUALITY=1`, 1600x900, temp saves): passed, no failures (the hall mean luminance, craft contrast and the 20 other checks of plan 318 and 383 as before). The assembly building's floor is clean apart from the towers' lattice shadow; the hangar's floor keeps its craft shadow and a few girder shadows.
