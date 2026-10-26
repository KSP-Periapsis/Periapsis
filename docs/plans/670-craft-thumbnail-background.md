# 670 - craft thumbnails on a plain background

Owner decision 2026-10-26: in the VAB the craft got lost among the gantry and building in its thumbnail (plan 649). A craft picture now shows only the craft.

## What changed
- `EditorScene.CraftLayer` (visual layer bit 17; a layer mask has 20 bits, bit 22 draws nothing) is added to every placed part's visuals by `MarkCraftLayer()` just before the capture. The editor camera still sees them by their editor layer.
- `ThumbnailCapture.Request(..., onlyLayer)`: the picture's camera culls to that layer, uses its own environment (flat ambient like the editor's, no sky) and an unlit vertex-coloured quad on the camera near its far plane as a soft vertical grey gradient (`BackdropTop` to `BackdropBottom`). The editor's directional light (cull mask: editor layer) lights the parts as before. Game-save (flight) thumbnails are unchanged.
- A canvas layer behind the 3D picture was tried first and drew over the craft; the quad is the working form.

## Check
`-harness editor`: the saved VAB craft's thumbnail has the backdrop colours at its four corners, 5.2 % of its pixels are craft; the SPH `Aeris 4A` is saved too and both pictures show in the craft load list (`editor-craft-list-thumbnails.png`).
