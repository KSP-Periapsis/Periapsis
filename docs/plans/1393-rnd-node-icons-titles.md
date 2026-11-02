# 1393: R&D node icons and titles with a tree mod

**Status:** done (see Outcome). Task: `1393-rnd-node-icons-titles-task.md`.

## Problem (owner, 2026-11-02, Community Tech Tree installed)
1. Many tree nodes drew an empty box instead of an icon.
2. Nodes showed no title text.

## Diagnosis
- `TechIcons` read only the install's stock `RDicon_*` textures. The mod's nodes give `icon = CommunityTechTree/UI/ctt_icon_<name>`, a GameData URL to a PNG: 64 distinct URL icons, all blank. The 63 stock names all resolve (no stock-name icon is missing on either install).
- Titles were drawn (`TechTreeCanvas.DrawTile`) only for a tile wider than 60 px. The 144-node tree opened zoomed to fit at about 0.4, a 58 px tile: icon only. In addition the mod's titles are `#LOC_CTT_...` keys, and `LocalizationDictionary.IsAutoLocReference` knew only `#autoLOC_`, so they would have shown as raw keys.

## Change
- `TechIcons`: a value is a stock icon name, else a GameData URL (`.png`, `.dds`, `.jpg`, `.tga`); one that is neither is logged once.
- `LocalizationDictionary`: `#LOC_...` keys are tags like `#autoLOC_...`.
- `TechTreeCanvas`: a tree whose fit zoom is below `ReadableZoom` (0.6, about an 84 px tile) opens at that zoom with the start node centred (Fit still gives the overview); a title shrinks until its longest word fits.
- `tech` harness: counts come from the loaded tree; stock-only counts (61 nodes, 79 links, max zoom) apply only on the stock tree.

## Outcome
Modded install (CTT + Near Future): 144 nodes, 176 links, 127 distinct icons found, 0 missing (before: the 64 URL icons blank). Stock install unchanged (61/79, 0 missing). The original game also shows a title beside each node icon.
