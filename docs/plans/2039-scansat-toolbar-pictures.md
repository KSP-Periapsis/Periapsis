# Plan 2039: SCANsat's toolbar pictures (the uGUI picture path)

**Branch:** `2039-scansat-toolbar-pictures` (from `experimental-native-modssupport`, 0ee5bac1). **Follows:** plan 2037, which left the six toolbar
buttons without pictures (`scanToolbar` check failing).

## Problem

SCANsat's `SCAN_Toolbar` (flight) has six toggle buttons and the big map's header and layer buttons. Their pictures showed nothing in the head.

## Causes

Measured with `ScanToolbarDumpTests` (a throwaway dump over the install's `scan_prefabs.scan`, removed before commit):

1. **A picture under a control was never walked.** Each `*_Button` / `*_Toggle` has a child `Image` (the icon, `SCANsat_AppLauncherSmall_Icon` etc.)
   beside its `Background` (targetGraphic) and `Checkmark`. `CanvasUiRecorder.Control` returns true for a `Button` or `Toggle` before its children are walked,
   and `Walk` descended only into children that hold a control (`HoldsControls`). The icon child was dropped, so no `Texture` element was recorded.
   This is the cause of the six toolbar buttons. 2037 tried the first child Image as the picture source in the bundle layer, which could not reach the
   recorder; the recorder is where it is lost.
2. **Large icons packed in another file's atlas had no texture.** `SCAN_Settings_Icon_Large`, `SCAN_Zoom_Map_Icon_Large`, `SCAN_Overlay_Icon_Large`,
   `SCAN_Instrument_Icon_Large` are sprites of `scan_prefabs.scan` whose `m_SpriteAtlas` is an external reference (file id 2, the icon bundle). `AtlasEntry`
   read only a local atlas pointer, found nothing, and the sprite fell back to a 0 by 0 texture. This is the same external-reference gap 2037 closed for
   sprites, applied to the atlas. These are the big map's "empty square icon buttons". It is one of the 38 references 2037 left unresolved.

## Changes

- `modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`: a child of a control that draws a picture (`HoldsPicture`: an enabled Image with a sprite or a
  RawImage with a texture) is a part of that control and is walked. The control's own graphics (`OwnGraphics`: its `targetGraphic` and a toggle's
  `graphic`) do not count, or every toggle's skin would be drawn twice. [H] A picture part whose centre falls outside its control is centred in the
  control: stretch-anchored icons with a large anchored offset (the big map's Save, Settings and Refresh icons sit 76 canvas units right of their
  buttons under the placement rule) would otherwise draw outside the window. The mod's own layout that would move them back is not reproduced.
- `modhost/Runtime/BundlePrefabs.cs`: `ExternalOwner` (the prefabs of the file an external id names, built once), `AtlasEntry` reads an external atlas in its
  own file's context and returns its owner; the atlas texture is resolved there.
- `modhost/Tests/ScanIconsBundleTests.cs`: `A_large_icon_packed_in_the_sibling_atlas_has_its_picture` (install tier).

## Measurements

- ModBundleTests before the change (base 0ee5bac1, corpus KSP-modtest): 8 of 8 pass.
- After the recorder change alone: `Scansat_window_opens_from_its_toolbar_button` fails (the skin images of the big map's toggles were walked and
  the Save/Settings/Refresh icons drawn outside the window, right edge 911 in a 842 window); `System_heat_window_opens_from_its_bundle` fails (a picture
  at x -3). Own-graphic exclusion and the centring rule fix both (ModBundleTests 8 of 8).
- Touched tests: `ScanIconsBundleTests`, `CanvasUiTests`, `CanvasLayoutTests`, `BundleTextureTests`, `ModBundleTests` with the corpus: 28 of 28.
- Harness `-harness editor-part-mods -mods-scene-toolbar` (corpus KSP-modtest, the standard list): `scanToolbar` passes, 6 Texture elements and
  `picturesNotLoaded` empty; the flight strip picture (`flight-scan-toolbar.png`) shows six icon buttons with pictures. The scenario still fails its end
  check on KerbalEngineer's `COMPACT` toggle above the title strip (plan 2036's area; the same failure as plan 2037's two runs).
- Space-centre big map (`hub-scansat-window.png`): the header and bottom icon buttons and the left layer column draw their pictures.
- Quick tier: ModHost 483 of 491 (8 skipped), Data 1388 of 1388, Sim 6222 of 6223 (1 skipped). GUI and window classes: 167 of 167.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Open

- The centring rule is [H]. If the mod's real layout puts the header icons inside their buttons, the rule is redundant; a check against the reference picture
  of the big map header would settle it.
- The big map's layer buttons without labels: not checked in this plan.
