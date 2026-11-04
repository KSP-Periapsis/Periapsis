# Plan 1472: modded part visuals

**Branch:** `1472-modded-part-visuals`. **Task doc:** `1472-modded-part-visuals-task.md`.
**Provenance:** [P]. Rules from the shipped model files and configs of the owner's modded copy (CKAN install: 1,428 parts, 2,509 `.mu` files, ReStock, ReStock+, Firespitter, B9, Near Future, WBI, DMagic, ...) and from the mods' configs read as text; no decompiled code.
Counts are parts of 1,428 (1,405 have a model) unless the unit is named; they come from a throwaway census over the modded copy, not from the pictures.

Owner reports from testing with mods (16). Most share a cause; every fix is general, none names a part.

## Causes, what they cost, what changed

| # | Cause | Reports | Parts affected | Fix |
|---|---|---|---|---|
| A | A mesh on an object with **no renderer** (no material list, tag 8) was drawn with material 0; the original draws nothing for a mesh filter alone. Mods keep helper meshes this way: gear `Cube`/`Bounds` boxes, a ring of `COLBAYSIDE` boxes, a hull copy (`Module_Command_NoRCS`, 1,706 vertices, z-fighting the real hull: the "texture faults"), a jetpack and cylinder under a pod, the heat shields' `fairing` stand-ins (untextured), a flat `Plane` under a ReStock+ hemisphere. The stock models had none: the collider-name rule already hid all 627 of theirs. | 3, 4, 5, 6, 9, 10, 12, 13, 15 | **38** (Firespitter 9, Near Future Spacecraft 8, ReStock-modelled stock parts 5, ReStock+ 5, Mk2 Expansion 4, B9 3, WBI 2, NFLV 2); **179 meshes** of 2,509 files; 0 stock models | `PartMaterialRules.IsRendered`: an object that names itself and has no material list draws nothing |
| B | The material list covers the object's mesh filter, not its **collision mesh**: the builder let a collision mesh ahead of the drawn one use up an entry, so the drawn one took entry 0 (the HL cockpit's hull took the flag's white material; the Cheetah's shrouds the additive engine glow: a white box) | 8, 12, 14 | **25** (Mk2 Expansion 7, Firespitter 7, B9 4, ReStock-modelled stock parts 4, WBI 1, SCANsat 1, stock expansion 1); 63 objects, 10 of them in stock models (the grapple arm bases, the service bay's RCS mounts, the old HECS2) | `ModelBuilder.AddMeshes`: a collision mesh does not advance the material cursor |
| C | The model reader stopped at a **per-vertex int32 array inside the mesh** (sub-tag 32 before the index marker; docs/02 section 8.11 has it as a chunk after the mesh), so the part fell back to the placeholder cube | 8 | **1** (the Cheetah's ReStock model; all 2,509 files parse now) | `MuMeshExtractor`, `MuReader` (both mesh readers), `MuTextureTable`: sub-tag 32 skips vertexCount x 4 bytes |
| D | A variant or switch that names an object which is **also the model's root** (the ReStock probe cores call the root `HECS2` like the mesh under it) hid the whole part: "HECS2 = false" for the gold variant | 11 | **7** (QUBE, HECS, OKTO2, OKTO, HECS2 probe cores; two I-beams); none names the root alone | `GodotClipTree.FindBelow` for variant, B9, shroud and mount lookups (the root never matches) |
| E | The **depth-mask** placeholder of the ReStock intakes (a second `MODEL`: an unlit blue disc) is turned into a mask by `ModuleRestockDepthMask { maskTransform }` at start; we drew the blue disc over the opening | 7 | **49** (ReStock-modelled stock parts 31, ReStock+ 14, NFLV 4) | `DepthMaskData` reads the key, `PartVisibility.HideDepthMasks` hides the object in the flight and editor templates |
| F | A part with **no model key** (the Firespitter oblong multi-tank) took no model | 3 | **1** (22 others have none and stay so: 13 DMagic parts name a Universal Storage model that is not installed, 9 prebuilt figures and the flag) | `PartModelPathResolver.ImplicitModel`: `model.mu` beside the config, else the one `.mu` there |
| G | A model carries the colour a **heat or throttle colour changer starts from at full** (a ReStock booster's nozzle is authored white `_EmissiveColor`); the module sets the curve's start (black) when the part starts, flight does it every frame, the editor never ran it | 1 | **116** with such a changer over a lit material (stock-named 46, Near Future 45, ReStock+ 12, other 13) | `EditorPartModels.Instance` applies the shared `PartGlow` at rest (engine off, cold) |
| H | The **ReStock parachute canopy is a skinned mesh deployed by its bones**: the clips move and scale the bones under the canopy's root bone (the canopy root itself has no curve), and only the canopy object's scale was sampled: a tiny canopy that stays on its part | 2 | **5** ReStock-patched chutes (Mk16, Mk16-XL, Mk25, Mk2-R, Mk12-R share one model file and its clips) | `ChuteNodes` poses every object a deploy clip names that this model has (the stock chutes, one object's scale, keep the old path) |
| I | A colour changer's **plural renderer keys** (`includedRenderers`, `excludedRenderers`, comma lists; 22 files) were not read, only the singular ones. The Pug's throttle glow (`_TintColor`, `includedRenderers = EngineCoreGlow`) then coloured every surface, and its plain shroud, which has no emissive mask to skip it, became an additive black plane: invisible, outline still there | 16 | **27** use a plural key; **19** drive a base colour through it and lost surfaces (13 ReStock+ engines and boosters, 6 Making History engines re-modelled by ReStock: torch, Pug, valiant, caravel, galleon, schnauzer, ursa, anvil, castor, boar, cherenkov, corgi, panda, KE-1, TX87, I2, J10, RK-7, RV-1) | `StateDriverModules.Renderers` reads both keys and lists; `PartGlowNodes` matches any listed name |

## Reports checked and found not to be a bug

- 4, "half a sphere": the part is a hemisphere by design (`1.25m Hemisphere`); the flat sheet was cause A.
- 5, red hub of the Firespitter biplane gear: the hub (`Rim`) is the model's own, drawn with its texture; the boxes round it were cause A.
- Negative-scale children (plan 1480's hint): Godot flips culling for a negative-determinant node; the pods' mirrored `ShroudA`/`ShroudB` (scale -1) draw correctly in the pictures, and the Pug shroud's triangle winding has the sign of the frame's. No change.

## Verification

Harness `editor-part-mods -mods-parts 0 -mods-shots <a,b+c>` (new: each named part, `a+b` a stack with b snapped under a, two camera sides, a picture each, plus the list of placed meshes that draw through an additive glow override; `PERIAPSIS_QUALITY=0`,
`--max-fps 30 --audio-driver Dummy`, temp saves and settings, the modded copy) and `chute` with `PERIAPSIS_CHUTE_SHOT=30:15:12`. Pictures looked at, before and after: HECS2 (gone, then the gold foil probe), HL cockpit (white, then dark and textured),
Cheetah (placeholder cube, then the engine with its shroud), mini and ramp intakes (blue disc gone, also in the catalogue icon), hemisphere tank (no sheet), service bay (no ring of boxes), Mk4 and Mk3-9 pods (no cylinder, no z-fight), Firespitter
multi-tank (a model, not the gray cube), nose ASAS and biplane gear (no helper boxes), Mallet booster (nozzle dark), Pug and Torch with a tank below (shrouds drawn; the Pug's was invisible), the Mk16 chute in the `chute` scenario (a canopy a
few metres wide, then a small flag on a thread). `editor-part-mods` placed-mesh list after the fix: only `EngineCoreGlow` planes draw additively.

Tests: `ModPartModelRulesTests` (implicit model: one `.mu`, a `model.mu`, several, none; the depth-mask key), `MuObjectTreeTests` (sub-tag 32 inside a mesh), `PartColliderDraw330Tests` (renderer-less rule), `ModuleStateVisualsTests` (plural renderer
keys). Quick tier: 1,195 Data and 5,492 Sim passed (before the last two tests were added; rerun at the merge).

## Left open

See `known-bugs.md` ("Modded part visuals").
