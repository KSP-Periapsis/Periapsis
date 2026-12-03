# 1914: KIS item icons framed in their slots

**Status:** partly done. The camera KIS sets up is now honoured (orthographic, its size, its layer, its light, its clear colour), and the picture is lit. The target (coverage at least 30 % per item) is **not met**: the items are small against KIS's fixed frame, and the wrench draws nothing. Committed on `1914-kis-icon-framing` (from `origin/experimental-native-modssupport`), not pushed, not merged.

## What was asked

In the KIS inventory window (plan 1901) the item icons were small specks in a slot's corner, and the wrench (slot 0) drew nothing. Frame each icon in its slot as the container's own icon is, using the camera KIS sets up, and make the wrench draw. Measure per slot: coverage and mean brightness.

## What KIS sets up (read with IL token scans of `KIS.dll`, no body run)

`KIS_IconViewer.MakePartIcon` (the part path; the inventory's icons are made by it through `KIS_Item.EnableIcon(resolution)`, which KIS's own DLL does not call, so the caller is outside `KIS.dll`):

- Camera child of a `KASCamItem<shift>` object at `(shift, 0, 0)`, rotation identity, so it looks down +z.
- `orthographic = true`, `orthographicSize = 0.75` (a 1.5 m tall view), `clearFlags = SolidColor` (background not set: the engine default, alpha 0), `cullingMask = 1 << 22`, near and far not set (engine default 0.3 and 1000).
- The render texture is `new RenderTexture(size, size, 8)`; the size is the icon resolution argument (64 for the drag icon). The model is `iconPrefab` placed at `(shift, 0, 2)`, rotated `Euler(-15, 0, 0)` then turned by `(0, -30, 0)`, and rendered.
- A directional `KASLight` (intensity 0.4, cull layer 22) is made by `ReserveCameraSpot` **only when `HighLogic.LoadedSceneIsFlight`**. In the editor no light exists, so the editor's icons are lit by ambient alone.

## Cause (measured, not assumed)

Before this plan the rasteriser drew any camera as a perspective camera with the engine's default 60 degree field of view, ignored the directional light, and filled the picture with transparent. With the camera at `x = 4` and its model at `z = 2`, a perspective view of a 0.16 m book (the guide) covers a small share, and the container's model, which sits at `z` 0.7 to 3.3 on the same layer, was drawn across the picture.

## Fix

- `modhost/Stubs/UnityEngine.CoreModule/CameraRaster.cs`:
  - Orthographic projection: `x / (orthographicSize * aspect)`, `y / orthographicSize`, depth still the view z.
  - Far clip: triangles beyond `farClipPlane` are dropped with the near-clip ones.
  - A solid clear colour fills the picture (`clearFlags = SolidColor`); other modes stay transparent.
  - Lights: enabled **directional** lights whose culling mask holds the renderer's layer, direction = `-transform.forward` in view space, intensity and colour per channel, Lambert, two-sided. Ambient `AmbientLight = 0.6` is added to every surface [H: not read from the scene; an assumption chosen so the lit faces read as lit].
  - Diagnostics: the camera's projection, clip, clear colour and lights; the covered pixels and their box; each drawn renderer's name, vertex count and view-space box; the last 16 renders (`CameraRaster.Recent`).
- `modhost/Runtime/NativeModuleProvider.cs`: `CameraRenderNote` reports the recent renders, not only the last.
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`: per slot, `coverage` (the share of the slot's area the icon's opaque pixels cover: the overlap of the icon rectangle with the slot, times the opaque fraction of the icon's texture) and `mean brightness` (RGB average of the opaque pixels, 0 to 1), read from the published pixels (`ExternalTextures`).
- Tests (`modhost/Tests/CameraRasterTests.cs`, 6 pass): an orthographic 1 m square at 2 m covers `(1/1.5)^2` of the picture (0.42 to 0.47); a solid clear colour fills the corner, and the model is in front of it; a head-on directional light of 0.4 lifts the centre from about 153 (ambient alone) by more than 80.

## Measured

Harness: `-harness editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` set to the same 57 GameData folder names (`KSP-modtest`, read only), `--max-fps 30 --audio-driver Dummy`, fresh `-saves`, `-content-settings` and `-out` per run. The before run is the HEAD rasteriser with the new harness metric; the after run is this branch.

| slot | item | before: coverage / brightness | after: coverage / brightness |
|---|---|---|---|
| 0 | KIS_wrench | no texture, 0.0 % / - | no texture, 0.0 % / - |
| 1 | KIS_electricScrewdriver | 0.3 % / 0.66 | 0.6 % / 0.89 |
| 2 | KIS_guide | 10.9 % / 0.68 | 0.4 % / 0.80 |

The before figure for the guide is inflated: its picture covered 2952 pixels of 16384, most of them the container's model drawn in perspective; after, the same picture covers 67 pixels (the book itself, 0.16 m wide in a 1.5 m frame). The per-slot figure is the honest one only where it is a single icon.

Last render after (the guide's, camera at x = 4): orthographic, size 0.75, far 1000, `1 directional light, toward (0,0,-1), intensity 0.4, layer 0x400000`, ambient 0.6; 3 renderers on layer 22, 1266 triangles, 0 clipped; covered box x 57 to 70, y 61 to 67 of 128.

Screenshot: `<scratchpad>/p1914-kis.png` (after), `<scratchpad>/p1914-kis-before.png` (before). In the after picture the container's icon (top left) is a grey model filling its box; the screwdriver and the guide are two small dark specks with their `x1` labels in the top-left corner of their slots; slot 0 is empty. Brightness is visibly lit, not dark.

## Why the target is not met

- **The item models are small for KIS's frame.** KIS sets a fixed 0.75 m half height at 2 m; the book is 0.16 m and the screwdriver 0.17 by 0.2 m, so they cover well under 30 %. The container fills its icon because it is large. Honouring the camera as KIS sets it gives these numbers. Whether the real game scales an item's icon model to its frame is **not determined here** (the icon prefab is made by the host's `GetIconPrefab`; the shipped game's behaviour needs a shipped-game reading). If it does, the fix is in the prefab's scale, not in the rasteriser.
- **The wrench draws nothing.** No renderer of the wrench's model is on layer 22 in any render (the layer-22 renderers are the screwdriver, the book and the container), and no icon camera renders for slot 0. No exception is logged. Not investigated further in this plan: the next step is to find which icon root the wrench's `EnableIcon` creates, and whether its model's renderers are made on another layer.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after), `--no-incremental` run in the same worktree before the commit.
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter CameraRasterTests`: 6 passed.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set): Data 1335 passed, Sim 6196 passed (1 skipped), ModHost 332 passed (7 skipped), 0 failed.

## Open

- Icon framing to 30 %: depends on whether the real icon prefab is scaled to fit (see above).
- Wrench slot: no icon camera renders for it (see above).
- The host's ambient value 0.6 is an assumption [H]; the scene's ambient is not read.
- Editor only: KIS makes its key light in flight only; a flight-scene icon has a directional light the editor's does not, and this plan did not measure that scene.
- The harness game needs `-mods` (its `mods.txt` is otherwise empty, so the editor catalogue holds no mod parts). The 62-entry list of plan 1901 is not recorded in the repo; the 57 folder names used here are the GameData mod folders of `KSP-modtest` (all but `Squad` and `SquadExpansion`).
- Items are still placed by the harness-only `DebugAddKisItems` path (plan 1901).
