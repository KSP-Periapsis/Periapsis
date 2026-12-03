# Plan 2037: SCANsat's icons and the flight camera stand-in

**Branch:** `2037-scansat-icons-flightcamera` (from `experimental-native-modssupport`). **Source:** the native host's two open gaps (plan 2035's Open list, and the `MissingMethodException` lines of a space centre and flight run).

## Problem

1. **SCANsat's toolbar strip (`SCAN_Toolbar`) and its scan-map squares have no pictures.** The strip is a prefab in `scan_prefabs.scan`; its buttons take their
   sprites from `scan_icons.scan` (`SCAN_UI_Loader.loadIcons`, `LoadAllAssets<Sprite>`, names matched in code).
2. **`PQSManager.PQSWrapper.Update` throws `MissingMethodException` ten times a run:** `FlightCamera.get_Target()` is missing from the stand-in. The mod's
   wrapper is muted after ten consecutive frames.

## Causes

### Icon bundle: three gaps in the host's bundle reader (`modhost/Runtime/BundlePrefabs.cs`)

Measured with a throwaway probe over the install's `scan_icons.scan` (94 objects, Unity 2019.4.18f1, serialized version 21):

- **Only the container answers `LoadAllAssets`.** `Assets()` returned the 59 container entries. The SCAN toolbar sprites (`SCAN_Settings_Icon`,
  `SCAN_Zoom_Min`, `SCAN_LockOpen`, ...) are not in the container, so `LoadAllAssets<Sprite>` never returned them.
- **Packed sprites have no texture of their own.** 33 of the sprites are packed in the `UI_Sprite` `SpriteAtlas`: `m_RD.texture` is null, the atlas's
  `m_RenderDataMap` gives the atlas texture (`sactx-256x256-…`, 256x256, decoded) and the rectangle, keyed by the sprite's `m_RenderDataKey`. Those sprites
  resolved to a 0x0 texture, so they had no pixels.
- **References into another file were dropped.** The prefab's `m_Sprite` references use file ids 1 and 2: the externals are `scan_unity_skin` (file 1) and
  `scan_icons` (file 2), named by their serialized node names (`archive:/CAB-…/CAB-…`). `Resolve` returned null for any file id above 0, and the reader
  discarded the externals list. Of 436 sprite references in `scan_prefabs.scan`, 398 now resolve (327 with visible pixels); before, every reference into the
  other files was empty.

### Flight camera: members the corpus binds that the stand-in lacks

`docs/analysis-tools/modil` over the 115 mod DLLs of `KSP-modtest` (`--refs "FlightCamera::"`, names per DLL): `fetch`, `mainCamera`,
`SetCamCoordsFromPosition`, `updateActive`, `mode`, `get_Distance` were already in the stand-in. Missing:

| Member | Used by | Shape (from the IL) |
|---|---|---|
| `get_Target()` | `PQSManager.PQSWrapper.Update` (3 call sites, flight scene) | property, returns a `Transform` (its `position` is read and it is stored as `PQS.target`) |
| `cameraAlt` | `Atmosphere.CloudsPQS.Update` (`ldfld`/`ldflda`) | `float` field |
| `CycleCameraHighlighter()` | `ROUtils.DragCubeTool` coroutine | no arguments, no result used: `void` [H] |

## Changes

- `data/Bundles/BundleFile.cs`: the externals are kept (`BundleFile.Externals`, `BundleExternal(AssetPath, PathName)`); `SerializedName` is the file's own
  node name.
- `modhost/Runtime/BundleLinks.cs` (new): `BundleLinks` (the finder, built prefabs per name, a cycle guard) and `BundleSiblings.In(path)`, which reads the
  UnityFS files beside a bundle one at a time, only when a reference names one not read yet.
- `modhost/Runtime/BundlePrefabs.cs`: `Resolve` splits same-file and external references; `Assets()` adds the sprites and textures outside the container;
  `SpriteOf` takes an atlas-packed sprite's texture and rectangle from the atlas render-data entry.
- `modhost/Runtime/NativeWorld.cs`: the asset-bundle reader passes `BundleSiblings.In(path)`.
- `modhost/Stubs/Assembly-CSharp/FlightState.cs`: `FlightCamera.Target` (the flight's active vessel transform, `FlightGlobals.fetch.activeVessel`,
  null before a vessel [H]: the head owns the view and gives the host no camera target), `cameraAlt` (0 [H]: the head gives no camera height), and
  `CycleCameraHighlighter()` (no-op [H]).
- `godot/Scripts/Harness/Editor/EditorCheck.ModScenes.cs`: `-mods-scene-toolbar`'s flight leg presses SCANsat's toolbar button, shots
  `flight-scan-toolbar.png` and checks every texture element of the SCANsat window has a published picture with visible pixels (`scanToolbar` in the report).
- `modhost/Tests/ScanIconsBundleTests.cs` (new, install tier): packed toolbar sprite is an asset with the atlas picture at its rectangle; sprites outside the
  container are assets; a file id names the bundle beside it; the prefab bundle lists its icon bundle as an external.

## Measurements

MissingMethodException lines in `godot.log` of `editor-part-mods -mods-scene-toolbar` (the scenario runs the editor, the space centre and the flight):

| Run | MissingMethodException lines | Note |
|---|---|---|
| before (`origin/experimental-native-modssupport`, 78bfc73b) | 11 (10 `FlightCamera.get_Target()` + 1 muted-type summary) | scenario ends with the window-chrome check (plan 2036's area) |
| after (this branch) | 0 | flight leg reached; scenario still fails at the plan 2036 window-chrome check |

Bundle layer, measured by a throwaway probe over `scan_icons.scan` and `scan_prefabs.scan` (since removed): `Assets()` 59 to 91 entries; prefab sprite
references 436, resolved 398, with visible pixels 327. The packed toolbar sprites now reach `LoadAllAssets` with the atlas picture at their rectangle
(`ScanIconsBundleTests`, 4 pass).

## Open

- **SCAN_Toolbar's six toggle buttons draw no pictures.** The strip is found in flight (canvas window `SCAN_Toolbar`, six `Toggle` elements, no `Texture`
  element), so the canvas recorder records no picture for them. Tried and reverted: the toggle's `targetGraphic` and the first enabled child Image with a
  sprite; neither gave a picture. The `scanToolbar` harness check fails on this. Next step: find which object under the toggle carries the icon.
- The scenario's end check (KerbalEngineer's `COMPACT` toggle starts above the title strip) fails in both runs. It is plan 2036's territory and was not
  changed here.
- `FlightCamera.Target`, `cameraAlt` and `CycleCameraHighlighter` are stand-ins with [H] values. A head that pushes its camera target and height to the
  provider per frame would give the mods real values.
