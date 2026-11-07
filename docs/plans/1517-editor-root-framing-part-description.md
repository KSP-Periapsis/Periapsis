# Plan 1517: editor frames the root part, part hover shows the description

**Status:** done. **Branch:** 1517-editor-root-framing-part-description.

## Problem
1. Placing the first (root) part in the editor left the camera where it was: the part could sit small or off-centre in the view. The original zooms to it.
2. A part tile's hover card in the editor's parts menu showed title, origin and numbers but not the part config's `description`, which the original's part tooltip shows.

## Change
1. `EditorPlacementController.RootPlaced` is raised after the first part is placed and drawn (`Pick`, not later parts, not a subassembly). `VesselEditor.FrameRootPart` puts the orbit target at the middle of the part's box (`EditorScene.CraftBounds`) and the camera at `EditorRootFraming.Distance(boundsRadius, fov)` (`data/Scene`): the box's half-diagonal fills `Fill` (0.45 [H]) of the view's height; the camera clamps it to the room's distance limits.
2. `PartNameResolver.ResolveDescription` reads the config's `description` and localises it as the title is (a key the install dictionary resolves, or literal text; an unresolved key gives none, never a key as text). `PartInfoCard` has a `Description`; `PartInfoCardView` draws it under the title and origin (between two rules) and in the plain-text tooltip. `CataloguePanel.Description` is set by the editor.

## Tests
`PartDescriptionTests` (resolution through the dictionary, literal, unresolved/none; card carries the description; framing distance scales with bounds and gives the fill share). `-harness editor-catalogue` checks the camera distance and target against the root's box (`rootFraming` in the JSON) and that the first engine tile's tooltip contains its description; picture `editor-catalogue-hover.png`.
