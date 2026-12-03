# Plan 1780: Procedural Parts, the looks (the resized tank's black side, the top end, close pictures)

**Status:** partly done, branch `mod-procparts-6`, from `origin/experimental-native-modssupport` at `b7470508` (plan 1778). Owner's request via the lead, 2026-11-18.
Continues `1778-mod-procparts-5.md` (its "known problems left open": the resized side, the close pictures). Squashed and pushed to
`experimental-native-modssupport`; never `main`.

## Problem

Picture `C:\tmp\pp5-shots\resized-tank-close-pad.png` (plan 1778): the resized tank's side is solid black; its top end is a ring with a dark disc inside, so
no top cap is seen from above.

## Diagnosis (measured)

1. **The side was black because the material the mod textured was not the one the render channel read.** Procedural Parts sets the sides' and ends'
   textures with `renderer.material` (the renderer's own instance, made from the shared material). `NativeModuleProvider.RenderObjects` read
   `sharedMaterial`, so `mainTexture` was null and no texture file was carried (`tex=-` in every record, default and resized alike).
2. **The colour of those materials was black.** Their `_Color` was never set, and the stand-in's `Material.GetColor` reads an unset colour as black. The head
   multiplies the texture by the colour, so even with the texture carried the side stayed black (measured: the instance's `matColor` 0,0,0,1; with the
   texture carried and the colour unchanged the side sampled 41 to 67, still black-looking).
3. **Normals were inside out on mod meshes.** `GodotFrames.ModelBasis` = `SimBasis * diag(-1,1,1)` has determinant -1 (SimBasis is a rotation). The head
   takes each triangle's normal from the cross product of its transformed vertices, which for a reflection points the other way. Procedural Parts' winding
   is outward: its cap triangles' cross products agree with the normals it wrote (`mesh.normals` top +1, bottom -1, measured in the provider). After the
   head's transform the head's normals were the reverse. This is [P]: it was inferred from the determinant and the unlit dark top disc (sampled 41 with
   the texture removed, the same as with it), and the sign fix was then measured (below).
4. **The top end is still not drawn from above** (open, see Outcome). The mod's ends mesh is a record, its top cap covers the disc (projected area 2.119 against
   2 x 1.066 = 2.133 for the resized tank; 1.558 against 1.571 for the default), and removing the ends record from the head changes no pixel. The stock
   model's `ends` node (a ring with bolts, AABB about 1.5 m) is visible at the same place at first update, so the hidden-object channel does not hide it in the
   head. The cause is not found.

## Changes

- `modhost/Stubs/UnityEngine.CoreModule/Rendering.cs`: `Renderer.PeriapsisMaterialInUse` (the instance when one exists, else the shared material; reading it
  makes none). `Material.GetColor("_Color")` reads white when unset (the default a shader declares for it [P]); other unset colours stay black.
- `modhost/Runtime/NativeModuleProvider.cs` (`RenderObjects`): the colour and the texture are read from `PeriapsisMaterialInUse`.
- `godot/Scripts/ModRenderNodes.cs` (`Build`): a mesh object's triangle normals are negated when the model basis has a negative determinant. Lines keep their
  sign (a tube is built in the head's own space).
- `godot/Scripts/Harness/Flight/SiteCheck.cs`: `PERIAPSIS_SITE_CLOSE=tank-high` (the camera 3.0 m out and 3.4 m up, looking at the tank's middle: "from
  slightly above") and `tank-top` (4 m straight above; used for the open top, not a picture of the fix).

Tests:
- `RenderObjectStandInTests`: `The_material_in_use_is_the_instance_a_mod_wrote_on_and_the_shared_one_until_then`,
  `An_unset_main_colour_reads_white_and_any_other_unset_colour_reads_black` (no install).
- `ProceduralPartsFromDllTests.Procedural_tank_sides_and_ends_are_drawn_as_the_mods_meshes` (install tier): the in-use material of the sides and ends
  carries a main texture named after its object, and its colour is read (white).
- Targeted run on the install copy: `FullyQualifiedName~ProceduralPartsFromDllTests|RenderObjectStandInTests|ModelMeshReplacedTests`: 18 passed, 0 failed.

## Pictures

Harness: `-harness site -site pad -craft <file> -mods ProceduralParts`, `-sun-elevation 80`, `--resolution 1280x720`, `PERIAPSIS_QUALITY=0`,
`PERIAPSIS_HUD=off`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=ProceduralParts,ROUtils,KSPCommunityFixes,ModuleManager.4.2.3.dll`,
`PERIAPSIS_SITE_CLOSE=tank-high`, `--max-fps 30`, `--audio-driver Dummy`. Craft files written by the install tests (`PERIAPSIS_PP_CRAFT_DIR`).

| Picture | What it shows |
|---|---|
| `C:\tmp\pp6-shots\default-tank-close-pad.png` | The default tank from slightly above on the pad, sun 80 degrees. The side is textured (grey-blue, light bands), the top end is the ring with the dark disc (open, see below). |
| `C:\tmp\pp6-shots\resized-tank-close-pad.png` | The resized tank (diameter 1.165 m), same camera. The side is textured and lit (grey-white, no longer black). The top end as the default's. |
| `C:\tmp\pp6-shots\top-view-resized.png` | Straight above (`tank-top`): the ring with bolts and the dark disc, the deck through it. Shows the open top. |

Pixels (read with `System.Drawing`, the same spots in the pictures): the resized side before the change 41 to 67 (black-looking), after 116 to 120 (lit,
textured). The disc stays at 41 whether or not the ends record is drawn (`PERIAPSIS_SITE_CLOSE` runs with the record skipped, not kept).

## Outcome

- Done: the side is drawn with its texture (cause 1 and 2), and the mod's normals are the head's (cause 3, measured after the change: the ends' top vertices
  have normal +1.000 along the mod's up, the bottom -1.000; before the change the sign was inverted, [P]).
- Not done: the top end. The mod's ends record is drawn but the top of the tank reads open from above; the stock `ends` node of the built model is visible
  there. Entry in `docs/plans/known-bugs.md` ("the tank's top end is not drawn from above", plan 1780) with the next steps. An attempt that kept a
  hidden-object change for a part without an owner yet did not change the picture and was reverted.
- Side effects to check: `Material.GetColor("_Color")` reads white when unset, and the provider reads the instance material. Every mod part whose colour
  was never set (KAS cable, Procedural Parts' parts, others) changes its colour to the texture's own colours. The KAS cable picture was not re-taken here [P].
  Mesh objects' normals are now the mod's outward ones: any mod mesh drawn before was lit from the inside [P] (KAS and ReStock objects not re-checked).
- Quick tier after the change, rebased onto `a8d4c328` (plan 1779; the run before the rebase: Native 97, Data 1313, Sim 6186, 1 skipped): `dotnet test Periapsis.sln
  --filter "Tier!=Install&Tier!=Slow"`: Native 97 passed, Data 1318 passed, Sim 6187 passed and 1 skipped; 0 failed, all three `Passed!` lines. 0 `warning CS` in the test build; `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Install copy `C:\tmp\pp6-install`: the reference install with ProceduralParts 2.8.0.0, ROUtils 1.2.0.0, ModuleManager 4.2.3 and KSPCommunityFixes 1.41.1
  (SHA-256 matched plan 1769's table), reference `PartDatabase.cfg`. ModuleManager's three cache files set read-only in the copy so the corpus guard
  (plan 1659) passes. Removed with the worktree.
