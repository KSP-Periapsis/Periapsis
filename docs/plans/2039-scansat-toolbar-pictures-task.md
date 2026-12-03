# Plan 2039 task: SCANsat's toolbar pictures

Plan: `docs/plans/2039-scansat-toolbar-pictures.md`.

## Done

1. Dumped `SCAN_Toolbar` from the install's `scan_prefabs.scan` (throwaway test, removed): each toolbar button is a `Toggle` whose child `Image` is the icon; the big map's large icons name the icon bundle's atlas by file id 2.
2. `CanvasUiRecorder.Walk`: picture children of a Button or Toggle are parts (`HoldsPicture`), except the control's own graphics (`OwnGraphics`); a picture part whose centre falls outside its control is centred in it [H].
3. `BundlePrefabs.AtlasEntry`: an external atlas is read in its own file (`ExternalOwner`), with the atlas texture resolved there.
4. `ScanIconsBundleTests.A_large_icon_packed_in_the_sibling_atlas_has_its_picture` (install tier).

## Checks

- `ScanIconsBundleTests`, `CanvasUiTests`, `CanvasLayoutTests`, `BundleTextureTests`, `ModBundleTests` (corpus KSP-modtest): 28 of 28.
- GUI and window test classes (`Gui|Window|Canvas|Eve|Kerbal` filter): 167 of 167.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Harness `-harness editor-part-mods -mods-scene-toolbar` (run folder deleted; the PNGs were kept outside the repo): `scanToolbar` passes (6 Texture elements, `picturesNotLoaded` empty). The scenario still fails its end check on KerbalEngineer's `COMPACT` toggle above the title strip, the same failure plan 2037 records (plan 2036's area).

## Not done

- The big map's unlabelled layer buttons: their pictures now draw (left column), no label is added (the mod draws none).
- A check against the reference picture of the big map header (the centring rule is [H]).
