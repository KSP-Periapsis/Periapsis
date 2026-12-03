# 1901: KIS inventory item icons

**Status:** done for the head's inventory window: items are placed in a KIS container and their icons are drawn into the slots (2 of 3 items show a picture, see Measured). Committed on `1901-kis-item-icons` (from `1898-barnkit-facilities`), not pushed, not merged.

## What was asked

The Kerbal Inventory System's inventory window (plan 1871 opens it with its slots) drew no item pictures: an item in a slot showed its box, not its icon. Make the item icons appear in the head's KIS window, by whatever seam fits the host and the head.

## Cause

KIS makes each item's picture with `KIS_IconViewer` (the install's `KIS.dll`, read with `docs/analysis-tools/modsigs`: member references and signatures only): a `Camera` on its own layer (22) looks at a copy of the part's model and writes into a `RenderTexture`, and the window draws that texture with `GUI.DrawTexture`. Four things in the host stopped it:

1. The stand-in `Camera.Render()` was empty, so the render texture never got a picture; the GUI recorder kept only `Texture2D` objects, so a render texture reached the head as a named element with no pixels.
2. Items could not be placed in a container from the host: `KIS_Item`'s constructor reads the item part's prefab and its `AvailablePart` icon model, which no host path built for a part that is not on the craft.
3. Stand-in gaps the KIS code reaches while it builds the icon (found one per run from the exception and its metadata): `ModulePartVariants.variantList`, `ModulePartVariants.SetVariant`, `Part.baseVariant`, the generic `PartLoader.StripComponent<T>`, `GameObject.GetComponentsInChildren(Type)`, `ProtoPartResourceSnapshot.definition`.
4. The icon model's renderers are copied into the icon without being in the renderer registry (`Renderer.PeriapsisHolding`), so a picture built from that list was empty.

## Fix

- `modhost/Stubs/UnityEngine.CoreModule/CameraRaster.cs` (new): a camera with a target texture is drawn by a software rasteriser into the texture: the mesh renderers on the camera's culling layers (taken from the world's objects), a perspective projection from `fieldOfView` and the target's size, a depth buffer, one fixed light (Lambert, two-sided), the material's main texture where it has pixels and the material colour otherwise, transparent background. Triangles with a vertex behind the near plane are dropped, not clipped [H]. Orthographic cameras are drawn as perspective [H]. `Camera.Render()` calls it; a drawn render texture is refreshed at most once a second (`Gui.cs`, `GuiRecorder.cs`).
- `modhost/Runtime/NativeModuleProvider.cs`: `PublishedRenderTexture` publishes a drawn render texture's pixels to `ExternalTextures` under its own key, again only when its version changed (the path of plan 1625); the element names that key and the head draws it.
- `modhost/Runtime/NativeWorld.cs`: a part's prefab sets its `AvailablePart.iconPrefab` (the loader's entry, the one KIS reads); no instance did.
- Stand-ins (`modhost/Stubs`): `ModulePartVariants.variantList` (empty), `SetVariant` (false), `Part.baseVariant` (null), `PartLoader.StripComponent<T>` (no-op), `GameObject.GetComponentsInChildren(Type)`, `ProtoPartResourceSnapshot.definition` (looked up in the resource library). Each is marked [H] where it does not model the original.
- Harness only: `NativeModuleProvider.DebugAddKisItems` puts an item into a slot through `KIS_Item`'s constructor and `ModuleKISInventory.MoveItem` (reflection); the item's prefab is made from its definition (`WithEditorPart`). Nothing in the game calls it.
- Diagnostics: `FaultSite` names the member a mod exception faults on (IL offset and metadata tokens); `PERIAPSIS_FAULT_SITES=1` logs it with each mod exception.
- Harness (`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`, `-mods-part-sweep`): `-mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide` puts one of each into every KIS container of the sweep before its inventory opens. After the inventory press the KIS window is counted into the report's `kisInventory`: slot boxes (40 to 60 pixels), textures, textures with pixels, the count per slot, and the last camera render's note.

## Why not the head

The head already renders part pictures (`godot/Scripts/Editor/PartPreviewRenderer.cs`, editor only). Using it would need the host to name a part for each render texture, an asynchronous head-side render, and a picture in the flight scene where the KIS window also opens. The host renders the item's own model, and the picture reaches the head through the existing texture publish.

## Measured

Harness: `-harness editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide`, native host on, the 62-mod list, KSP-modtest, `--max-fps 30`. Runs 1 to 26 (about 15 minutes each); the table shows the steps that moved the result.

| run | step | result |
|---|---|---|
| 1-4 | item put in via `AddItem(ConfigNode, int)` | 0 items (name mismatch, then "Bad item config node") |
| 5-7 | `KIS_Item` constructor by reflection | NRE in the constructor (`SetPrefabModule`) |
| 8-9 | item prefab made from its definition | prefab present; NRE at the item node's `GetNode("PART")` |
| 10-11 | fault site named (IL offset, member candidates) | the item node must wrap its `PART` node |
| 13-16 | item node wrapped; then `ModulePartVariants.variantList`, `SetVariant`, `Part.baseVariant` missing | stand-ins added |
| 17-19 | `PartLoader.StripComponent<T>` (generic static), `GameObject.GetComponentsInChildren(Type)` missing | stand-ins added |
| 20-21 | `ProtoPartResourceSnapshot.definition` missing | stand-in added; **3 of 3 items placed (slots 0, 1, 2 in each of 2 inventories)** |
| 22 | `KIS_IconViewer` NRE at `AvailablePart.iconPrefab` | prefab sets the loader's icon model |
| 23-24 | icon set on the loader's entry | icon model present; window drawn |
| 25 | icon camera's children on layer 22 in the hierarchy, not in the renderer registry | renderers enumerated from the world's objects |
| 26 (final) | icon pictures drawn | **KIS window: 40 slot boxes, 3 textures, 3 with pixels, 2 slots with a texture, per slot [0,1,1,0,...]** |

Final run (26): `passed` true (the sweep's own checks). The container's own icon (the large top-left picture) draws the grey container model; the item icons in slots 1 and 2 draw, small and dark, with their `x1` labels. The third item's slot shows no picture (not investigated). Screenshot: `<scratchpad>/p1901-kis-inventory-items.png`.

The item pictures are small: KIS frames each item at its own size, and the rasteriser's framing and light are approximations [H]. A closer match needs a comparison with a stock reference (not measured here).

## Checks

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- `CameraRasterTests` (3, `modhost/Tests`): a quad 5 m in front of a camera is drawn at the centre and transparent at a corner; a mesh on a layer the camera does not cull is not drawn; a second refresh within a second draws nothing.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set): see the report.

## Open

- Icon framing and shading for small items; the third item's slot is empty.
- Items are placed by a harness-only path (`DebugAddKisItems`); the game's own pick-up path was not exercised.
- Pre-existing, not this plan: `KAS` and `TweakScale` NREs in the launch log, `Camera.RemoveCommandBuffer` missing.
