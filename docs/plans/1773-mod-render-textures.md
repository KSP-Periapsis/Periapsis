# Plan 1773: mod render textures (the KAS cable drawn with its texture)

**Status:** done on branch `mod-render-textures` (owner's request, 2026-11-18, follows `1765` and `1770`). Squashed onto `experimental-native-modssupport`; see the hand-back for the hash.

## Goal

Plan 1770 drew the KAS cable in its material colour only: its material names `KAS/Textures/ProceduralSteelCable`, the stand-in texture has no pixels, and the
DDS is not decoded in the host. The render channel of plan 1765 carried no texture at all. This plan carries a render object's main texture by its file
(the GameData path a mod's texture url names), with the material's texture scale and offset and the mesh's own texture coordinates, and the Godot head
loads the file with its existing loaders and applies it with the material colour. Generic: no mod name in the core (ADR-019). It does not touch the
texture lookup by GameData url that plan 1772 adds to the GameDatabase stand-in.

## Diagnosis

- The provider (`NativeModuleProvider.RenderObjects`) read the renderer's material colour and the mesh's vertices and triangles, and nothing else.
- The material's `mainTexture` is a stand-in `Texture2D` whose name is the url (`GameDatabase.GetTexture` makes `new Texture2D { name = url }` when the
  file is not a PNG the host reads). So the name is enough to find the file: `GameData/<name>` with a texture extension.
- The primitive shapes had texture coordinates from the vertex position (`x + 0.5`, `y + 0.5`): a cylinder's side then carried no wrap around it and no tiling
  along its length, so a texture would have been stretched wrong even if it were drawn.

## What was built

- **Sim contract** (`sim/World/ExternalModules.cs`, `ExternalRenderObject`): three optional trailing fields, `TexturePath` (the file, or null), `Uvs`
  (two numbers a vertex) and `UvTransform` (the material's texture scale x, y and offset x, y). Existing callers are unchanged (defaults).
- **Provider** (`modhost/Runtime/NativeModuleProvider.cs`): a mesh's main texture name is resolved to a file under `GameHooks.InstallRoot/GameData`
  (extensions `.dds`, `.png`, `.jpg`, `.jpeg`, `.tga`, `.mbm`), once per name for the life of the provider (`_renderTextureFiles`). The record carries the
  file, the mesh's coordinates (when there is one per vertex) and the transform. A change of the file, the transform or the coordinate array rebuilds the
  record (`RenderEntry.Surface`, `RenderEntry.Third`), as a change of the vertices does; an unchanged object is still one list entry. Lines carry no texture.
- **Primitive texture coordinates** (`modhost/Stubs/UnityEngine.CoreModule/PrimitiveMeshes.cs`, `TextureCoordinate`): a cube face spans 0 to 1 across its
  four corners; a cylinder's side wraps once around (u) and once along its height (v); a sphere goes once around and pole to pole; a cap keeps its position in
  the square. The engine's own layout is [P]; the vertex order is this stand-in's.
- **Head** (`godot/Scripts/ModRenderNodes.cs`): the mesh gets its coordinates (`ArrayType.TexUV`) when the record has them. The material is keyed by colour,
  texture file and transform; its texture comes from the shared `TextureCache` (the part models' loaders, cached per path, so a file used by two objects is
  decoded once), with `Uv1Scale` and `Uv1Offset` set from the transform. A texture that does not load leaves the colour alone and the cache logs why.
- **Harness** (`godot/Scripts/Harness/Flight/KasCableCheck.cs`): each object's log line names its texture file and its coordinate count.
- **Test** (`modhost/Tests/RenderObjectStandInTests.cs`): `A_cylinder_primitive_wraps_its_texture_once_around_and_once_along_its_height`.

## Outcome

- **The cable is drawn with its texture file.** `-harness kas-cable -mods KAS -site pad -sun-elevation 80 -craft kas-winch.craft`, with
  `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=KAS PERIAPSIS_SITE_CLOSE=cable PERIAPSIS_HUD=off` and a temp `-install` (the reference install
  plus KAS 1.12 from `github.com/ihsoft/KAS` tag `1.12`, its `GameData/KAS` and `GameData/CommunityCategoryKit`). The log: `render objects 1` (the cable,
  `mesh part KAS_W1_101 active True`, 70 vertices, 64 triangles) with `texture ...\GameData\KAS\Textures\ProceduralSteelCable.dds uvs 70`, and no texture
  decode warning. The link is made (`LinkToTarget returned True`, one session link).
- **Picture:** `C:\tmp\tex1-shots\kas-cable.png` (the whole frame, HUD off) and `C:\tmp\tex1-shots\kas-cable-zoom.png` (the cable region, four times
  nearest-neighbour). The cable is a straight dark steel-blue line about two to three pixels wide between the probe core on the left and the port on the
  right; it is no longer the white line plan 1770 recorded. The picture is too small to judge the texture's pattern, so the claim is "drawn from the file",
  not "the pattern is right" [P].
- **Cost:** the rope moved every tick while it swung (`recomputes in the last second 31, head builds 31` at 3 s, 30 at 4 s), as in plan 1770. The
  no-change case (a settled rope) was not re-measured in this branch.
- **Tests:** the quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): `ModHost.Native.Tests` 84 passed (the new fact among them),
  `Data.Tests` 1313 passed, `Sim.Tests` 6186 passed and 1 skipped (as before); 0 failed.
- **Warnings:** `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not done / gaps

- A texture a mod made from pixels (a `Texture2D` with pixels, not a file) is not carried; its object keeps the colour. The GUI channel's published
  textures (plan 1625) are the way to carry those, and are not used here [H].
- A texture whose name is not a file under GameData (a Unity bundle texture from the install's asset files) is not carried; the colour stays [H].
- The file is read by the head's loaders, so a DDS in a format the Godot loader does not read stays untextured and is logged once by `TextureCache` [H].
- A texture that was set on a material and then changed by the mod's own code (`SetPixels`) keeps its name and so its file; that case is not handled [H].
- Only the controlled vessel's objects are drawn, as in 1765 and 1770.
- The cylinder's texture coordinates changed for every cylinder the stand-in builds (the software raster path reads them too); no other picture was checked for that [P].
