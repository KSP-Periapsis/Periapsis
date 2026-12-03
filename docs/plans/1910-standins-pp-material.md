# 1910: stand-ins for the texture unload, the missing type, and Procedural Parts' white tank

**Status:** implemented on branch `1910-standins-pp-material` (from `1908-tweakscale-errors`, `1c90b163`). Committed, not pushed. Build `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## 1. Problem

Digest of `-harness launch` with the full native mod set (`PERIAPSIS_MODHOST_NATIVE=1`, `-mods` as in plan 1905, `-mod-log info`), install `<modtest-install>` (read only), before any change in this plan:

| # | site (digest key) | exception | before | after |
|---|---|---|---|---|
| 1 | `KSPTextureLoader.TextureHandleImpl.Destroy` (own, Kopernicus's `Injector.Awake`) | MissingMethodException | 1 | 0 |
| 2 | `KSPTextureLoader.TextureHandleImpl.Destroy` (engine coroutine `TextureLoader.GcCoroutine`) | MissingMethodException | 1 | 0 |
| 3 | `Kopernicus.UI.MissingTexturesPopup.MissingTexturesWindow.Build` | TypeLoadException | 1 | 0 |
| 4 | `Kopernicus.Logger..cctor` (`RemoveDirectoryRecursive`) | IOException | 1 | 0 (see section 6) |
| 5 | `TweakScale.PrefabDryCostWriter.WriteDryCost` (coroutine) | NullReferenceException | 1 | 1 |
| 6 | `TweakScaleCompanion.Frameworks.Waterfall.SanityCheck` (coroutine) | NullReferenceException | 1 | 1 |
| 7 | `TweakScaleCompanion.FS.SanityCheck` (coroutine) | NullReferenceException | 1 | 1 |
| 8 | `TweakScaleCompanion.KIAS.SanityCheck` (coroutine) | NullReferenceException | 1 | 1 |
| | `modExceptions.total` (`digestSum` agrees in every run) | | **8** | **4** |

Sites 1 to 4 are gone. Sites 5 to 8 are plan 1908's and are not touched here.

The "after" total is from the final run (run 6, section 4). Intermediate runs are in section 4.

## 2. What changed

**a. `UnityEngine.Resources.UnloadAsset(Object)`** (`modhost/Stubs/UnityEngine.CoreModule/Camera.cs`). A no-op stand-in with the signature the IL binds (`void UnloadAsset(Object)`, read with `modsigs` from `KSPTextureLoader.dll`). Nothing is held beyond the object, so nothing is released. Removes sites 1 and 2 as the first failure.

**b. `DragPanel`** (`modhost/Stubs/Assembly-CSharp/GameUi.cs`). A `MonoBehaviour` in the global namespace. Token scan of Kopernicus's `Assembly-CSharp` references (`modsigs`): `DragPanel` appears only as a type reference, with no member reference, generic method instantiation or other use that names a member of it, so the class needs no members. Removes site 3.

**c. Procedural Parts' white tank** (the fix, section 3). `ExternalPartMesh` carries the texture file, the mesh's coordinates and the material's scale and offset (`sim/World/ExternalModules.cs`, as optional parameters, so existing four-argument calls still compile). `NativeModuleProvider.GeneratedMeshesOf` (now an instance method) reads them from the renderer's material in use (`PeriapsisMaterialInUse`), as `RenderObjects` does. `EditorPartModels.ReplaceWithGeneratedMeshes` (now an instance method, called as `_models.ReplaceWithGeneratedMeshes` from `EditorScene`) loads the texture through the model builder's cache and sets it on the generated surface.

**d. Follow-on stand-ins.** Once a. was in, the texture loader's garbage-collection coroutine reached its size estimate for every texture (`KSPTextureLoader.TextureUtils.GetTextureSizeInMemory`), and each missing member it used threw at the first texture. Each run after a fix showed the next one, so these were added:

1. From the digest, in order: `Texture.graphicsFormat`; `GraphicsFormatUtility` `ComputeMipmapSize`, `IsCompressedFormat`, `IsSRGBFormat`, `GetTextureFormat`, `GetBlockSize`, `GetBlockWidth`, `GetBlockHeight` (`StockEngineTypesLoadable.cs`); `Texture2DArray.depth`; `Texture3D.depth`; `Texture.updateCount`; `CubemapArray.cubemapCount`.
2. From the list of member references in `KSPTextureLoader.dll` (`modsigs`, `UnityEngine.Texture*`, `Cubemap*`, `GraphicsFormatUtility`), not yet hit: `Texture.anisotropicFiltering` (static, with the `AnisotropicFiltering` enum).

The format queries answer the uncompressed RGBA8 case, the depth and count members answer one slice, and `updateCount` answers zero [H]: the stand-ins hold no array, no format and no pixel edits. The run after the last of these threw none of the member references above.

**e. Harness readout** (`godot/Scripts/Harness/Editor/EditorCheck.ProceduralParts.cs`, `-harness editor-part-mods -mods-procparts`). The provider line now reports each generated mesh's texture file and coordinate count. Each drawn node reports its albedo texture size and mean colour (`MeanColour`: every eighth pixel of the decompressed image). Used for the numbers in section 3.

## 3. Procedural Parts: why the tank was white, and the result

**Cause (measured).** The editor draws a placed Procedural Parts tank with the meshes the mod generated (plan 1868: `GeneratedMeshes`). Those meshes carried vertices, normals and triangles only. The head replaced the config model's meshes with them and used the config model's material, which holds none of the mod's texture. The mod sets its texture on the renderer's own instance (`renderer.material`, plan 1780), which the generated-mesh path never read. Before the fix the provider's `sides` and `ends` had no texture, and the picture was flat white (baseline run, `editor-procparts-set.png`, sun 80 degrees).

**Numbers after the fix** (`harness-editor-part-mods -mods-procparts`, sun 80 degrees, run `p1910-pp3`):

- provider: `ends` 64 vertices, texture `GameData\ProceduralParts\Parts\ends.dds`, 64 uvs; `sides` 66 vertices, texture `GameData\ProceduralParts\Parts\sides.dds`, 66 uvs.
- drawn: `generated sides` albedo 512 x 512, mean colour 0.83 (light grey); `generated ends` albedo 512 x 512, mean 0.43 (dark grey); the collider stays untextured (`albedo none`, hidden).
- `passed: true`.

**Picture.** Before: the whole tank is white, the top disc included. After: the top disc is dark grey, as its texture is; the sides are still near white. The sides' texture is light (mean 0.83), and under the editor's light it reads close to white. Its bands are not resolvable at this framing, so this picture does not confirm the side pattern. Plan 1780's pad picture shows the same texture grey-blue with light bands on the pad path (`RenderObjects`, which already carried the texture). A close editor picture of the sides is open (section 6).

## 4. Digest runs

| run | change added since the previous row | total | texture-loader hits |
|---|---|---|---|
| 0 | baseline (`1908-tweakscale-errors`) | 8 | `Destroy` x2, `MissingTexturesWindow.Build`, `Logger..cctor` IOException (1), TweakScale x4 |
| 1 | a., b., c. | 9 | `Texture.get_graphicsFormat` (3 coroutine + 1 Kopernicus); the IOException (1) |
| 2 | `Texture.graphicsFormat` | 9 | `GraphicsFormatUtility.ComputeMipmapSize` (5) |
| 3 | the `GraphicsFormatUtility` queries | 8 | `Texture2DArray.get_depth` (3 coroutine + 1 Kopernicus) |
| 4 | `Texture2DArray.depth` | 8 | `Texture3D.get_depth` (4) |
| 5 | `Texture3D.depth`, `Texture.updateCount` | 10 | `CubemapArray.get_cubemapCount` (5); a MechJeb `DrawGUI` NRE, caught, once (section 6) |
| 6 | `CubemapArray.cubemapCount`, `Texture.anisotropicFiltering` | **4** | none; TweakScale x4 only |

Run 6 is the final state. Its log has one `Method not found` left: `UniLinq.Enumerable.Reverse` in KSPBurst, a load warning that is not in the digest and is not changed here. The IOException (site 4) is absent from runs 1 to 6; it appeared in the baseline only.

## 5. Tests

- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = `<install>`, run after the last stand-in): `Periapsis.Data.Tests` Passed 1335; `Periapsis.ModHost.Native.Tests` Passed 325, Skipped 1; `Periapsis.Sim.Tests` Passed 6196, Skipped 1. Failed 0 in each, three `Passed!` lines, 0 warnings.
- Install-backed, `ProceduralPartsFromDllTests` (`PERIAPSIS_MOD_CORPUS` = a temporary copy of the mod folders, section 6): 8 of 8 passed, including the new `Procedural_tank_generated_meshes_carry_the_texture_their_renderers_draw_with`, which asserts each generated mesh names an existing texture file, names `sides` or `ends` in it, and has a coordinate per vertex.
- Build `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## 6. Open

- **Editor sides at close range.** The sides read near white under the editor light (section 3). A close picture with the sun high is the check; not taken here.
- **Sites 5 to 8** (TweakScale and its companions, plan 1908's section 6). Unchanged.
- **Kopernicus `Logger..cctor` IOException** (site 4): the file lock of parallel runs noted in plan 1905. Present in the baseline, absent in runs 1 to 6. Not changed by this plan; the baseline run may be the only one that hit it.
- **MechJeb `DrawGUI` NRE** (`MechJebModuleCustomInfoWindow`, `MechJebModuleStageStats.RunSimulation`): caught by the host, present in run 5 only. Not investigated; MechJeb's burn work is plan 1909's.
- **Corpus guard and ModuleManager.** `CorpusGuard` (plan 1659) fails the install-backed Procedural Parts tests on a copy of the mod folders, because ModuleManager rewrites its `ModuleManager.ConfigCache`, `ConfigSHA`, `Physics` and `TechTree` in `GameData` on each run, and the copy's paths differ from the install's. The tests passed once those four files were read-only in the copy. Anyone running these tests on a copy needs that step.
