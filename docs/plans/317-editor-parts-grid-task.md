# 317 task — editor part catalogue grid with previews and category icons

Read `docs/plans/317-editor-parts-grid.md`, `AGENTS.md` (hard rules: previews are rendered at run time and never written into the repo; targeted runs while working, full tests and regression once at the end), the step-4 Look brief in `docs/plans/godot/README.md` (style only), plans 274, 309, 319 Outcomes. Branch `317-editor-parts-grid`. Unity is frozen: `PartCatalogueUI`, `PartPreviewRenderer` and `StageIconAtlas` were read as a reference only.

## Blocks

1. `Editor/PartPreviewRenderer` (off-screen render, framing, queue, budget).
2. `Ui/CategoryGlyphs` (install glyphs through the texture catalogue), `VesselEditor.TextureCatalog`, `Boot.OpenEditor`.
3. `Ui/CataloguePanel` as icon bar plus tile grid; `UiTheme` tile and icon sizes.
4. Harness `editor-catalogue` (`EditorCheck.Catalogue.cs`, `BootFlow` registration).
5. Finish: `dotnet test Periapsis.sln` (`PERIAPSIS_KSP_INSTALL` set), `editor-catalogue`, `editor`, `editor-nodes`, `editor-staging`, `hub` at 1600x900.

## Report

Filled in the final report of the session.
