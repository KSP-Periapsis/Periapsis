# Plan 325: opaque part materials no longer drawn see-through

**Problem.** Plan 317 saw `MiniDrill` (and `RadialDrill`) previews ghostly and read it as "texture alpha taken as transparency".

**Census** (all 702 `.mu` files, `PartSubmeshMaterial325Tests`). The family rule was already right: only the Cutout, Transparent, Additive and DepthMask families leave the opaque mode (the stock shaders `KSP/Diffuse`, `KSP/Specular`, `KSP/Bumped Specular` ... are all `Opaque`, whatever their texture alpha, and Godot ignores alpha with transparency off). The real cause was the material *binding*: a skinned mesh (chunk tag 9) carries its own material list and its object has none, and `ModelBuilder` fell back to material 0. `MiniDrill`'s table is `DrillDust`, `DrillRocks`, `ksp_r_rockProbe_diff`, so its body was drawn with the dust particle material (alpha blended). Of 3,733 render submeshes the fallback changed the mode of 8: MiniDrill's body (blend to opaque), the grappling arm and claw sleeves (scissor or blend to opaque, five models) and one flag decal (opaque to blend, `TailFin`). Non-opaque submeshes 431 before, 425 after; each remaining one has a Cutout/Transparent/Additive/DepthMask family (asserted). `RadialDrill`'s material 0 is the opaque `Drill_Fixed`: its previews were not changed by this and were not see-through in the checked pictures.

**Fix.** `PartMaterialRules.SubmeshMaterial` (the object's renderer list wins, then the mesh's own list, then 0, as the Unity head's part loader reads it); `ModelBuilder.BuildMesh` uses it.

**Checks.** Data tests 1057 passed. `editor-catalogue` (search "drill" picture: both tiles solid), `heat`, `gearlights` (Aeris 4A, runway), `launch` exit 0.
