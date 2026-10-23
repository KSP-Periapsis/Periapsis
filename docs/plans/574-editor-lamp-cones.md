# 574 - The assembly building's lamp cones are faint, not stacked white haze

**Problem (owner, 2026-10-23, after plan 564).** "Those (lamp light) cones look multiplied and ugly; the lighting looks better." The hazy white cones under the VAB ceiling lamps read as stacked and too bright.

**Diagnosis.** The cones are the `model_vab_interior_lights_flood_single` housings' own additive quad (one mesh, one surface each; 13 in the level-2 assembly building, so one cone per lamp, none drawn twice; plan 559's per-object materials did not change them). Their material is the particle-additive shader (`Legacy Shaders/Particles/Additive`) with `_TintColor` (0.38, 0.38, 0.38, 0.24). `FacilityTreeBuild.Build` took `_TintColor` only as the flag "glow" and dropped its value, so every additive surface (cones, tier-3 haze meshes, runway and pad glows) was drawn at albedo white, alpha 1: neighbouring cones summed to a solid white haze. The shader draws 2 x tint x texture, so the right strength is albedo (0.77, 0.77, 0.77) at alpha 0.48.

**Fix.** `FacilityTreeBuild` keeps the `_TintColor` and sets the glow material's albedo to `min(1, 2 * tint)` per channel, alpha included. Every additive scenery material gets it.

**Harness.** `editor-light` lists the room's translucent meshes (`translucentMeshes`, `translucentCount`: name, blend mode, alpha, box). Its key-light comparisons (`buildCraftLuma*`) are measured with the lamp cones hidden: the haze had added the same amount to the shadowed and unshadowed readings and hid part of the real gap. Measured without it the build1 view (key grazing the far side) keeps 72 % of its unshadowed value (build0: 87 %), so that view's floor is 0.65 (build0 stays 0.85).

## Outcome

Level-2 assembly building: 13 housings, 13 cone meshes (1 surface each), alpha blend + add; before: albedo white, alpha 1.00; after: albedo 0.77, alpha 0.48. Shots (same build0 view, normal quality, tier 2): before `o574a`... (`editor-light-vab-build0.png` under the scratchpad's `o564i2`), after `o574d/editor-light-vab-build0.png`: the cones are faint, separate beams. `editor-light` passes at levels 1, 2 and 3 (no failures).
