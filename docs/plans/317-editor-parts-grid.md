# 317-editor-parts-grid.md — Godot editor: part catalogue as a grid of previews with a category icon bar

**Status:** DONE (2026-10-16). Godot head only (Unity frozen, ADR-017). **Branch:** `317-editor-parts-grid`

## Goal

The Godot VAB/SPH part menu is a grid of tiles, each a rendered picture of the part over its name, with a vertical bar of category icons on its left, as the Unity head's catalogue is, in the Godot kit's colours (`UiTheme`: dark translucent panel, cyan accent). No Unity colours.

## Solution

- **`CataloguePanel` (rewritten).** Left: a scrolling column of square icon buttons, one per category with parts, in the shared fixed order (`PartCatalogueQuery.CategoriesWithParts`); the active one takes the kit's `Active` look, the others a dimmed glyph; a search turns none of them active. Right: heading, search field, and a 3 column `GridContainer` of tiles (`UiTheme.EditorTileWidth`, `EditorTilePreview`) in a `UiKit.Scroll` (scroll-speed floor rule), and a count line. A tile is a `Button` (name = part name, so `ButtonFor`/`Pick` keep working) holding the picture over a two-line caption; the full display name is its tooltip. Categories, filtering, sorting and search are `PartCatalogueQuery`, unchanged. The panel is wider (`EditorCatalogueWidth` 420).
- **Category glyphs (`Ui/CategoryGlyphs`).** The Unity head draws the install's own glyph textures (`pods`, `engine`, ... and `<name>_selected` in `sharedassets6.assets`) through `StageIconAtlas.CategoryGlyph`; the Godot head does the same at run time from the shared `BodyTextureCatalog` (passed to `VesselEditor.TextureCatalog` by `Boot.OpenEditor`), with the same key mapping and the bright variant for both states (the inactive one dimmed by modulate). Rows are flipped like the stage atlas. Nothing is copied out of the install. A category with no glyph shows its initial (the catch-all "Other" has none).
- **Previews (`Editor/PartPreviewRenderer`).** Rendered at run time, in memory only (hard rule: nothing from the install is written into the repo; a user cache directory was left out: the first render of a category takes about a second, so a disk cache is not worth a second copy of game content). One off-screen `SubViewport` (160 px, its own `World3D`, transparent background, 2x MSAA) with an orthographic camera, a key light, a weak fill light and an ambient colour. The part is the editor's own model (`EditorPartModels.Instance`, the template the editor places). Framing: the 8 corners of each visible mesh's box in the stage; the camera looks along a fixed three-quarter direction (0.8, 0.55, 1.0) at the centre of the box and its size is the largest extent along the camera's right and up axes, plus 10 %. Meshes named `Collider*` and meshes whose centre is more than 30 m from the median centre of all the part's meshes (a drill head the animation would pose, standing 90 m off in the rest pose) are left out of the framing.
- **Lazy and budgeted.** `Request(names)` replaces the queue with what the panel shows now (a category switch or a search drops what was not rendered yet). Each frame the renderer reads back the picture drawn on the last frame and sets up the next part while its 5 ms budget lasts (at least one); the pool is one stage, so a part costs one frame of GPU and one of CPU, and the frame time stays near the idle frame time. `Ready` fires per part and the panel swaps the tile's texture.
- **Harness `editor-catalogue` (`EditorCheck.Catalogue.cs`).** See Outcome.

## Outcome

See the task doc. Numbers are in the final report of the session.

## Open

- The ModelBuilder gives the two drills (`MiniDrill`, `RadialDrill`) translucent materials (the texture's alpha is read as transparency); their previews are ghostly, as they would be in flight. Not changed here.
- The first frame that draws a new material is a 100+ ms hitch (shader compile); it happens once per material and is the same cost the flight scene pays.
