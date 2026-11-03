# 1454-crew-interior.md - normal maps and slim-suit rigs in the first-person room

**Status:** DONE for what it took on (2026-11-03); the rest stays in the stub `crew-iva-portraits`. Godot head. **Branch:** `1454-crew-interior`. Works down the stub after plans 403, 683, 787, 1110 and 1130. Owner: go, no approval stop; defaults follow the original game.

## What was already done (checked first)

Everything the stub's "what is done" lists is in `main`: rooms, seats, the first-person camera, window cameras (683), the moving gauges (787), the axis indicators, speed panel and button lamps (1110 slice 1), the warm cabin lamps (1130 = 1110 slice 2). The stub's open slices were 3 (overlay frame, normal and light maps), 4 (other rooms) and 5 (slim-suit rigs, unbound clips).

## Slices of this plan

| # | Slice | State |
|---|-------|-------|
| 1 | Normal maps of the room's materials: `ModelBuilder.UseNormalMaps` (off for parts, on for rooms and props), `TextureCache.LoadNormal` (a DDS is DXT5nm: x in alpha, y in green, unpacked as the asteroid's map is; other formats are plain RGB). 30 materials across the 23 rooms get one (`iva-spaces`, `normalMapsTotal`). | done |
| 2 | Slim-suit in-cockpit rigs: `CrewMember.SuitName` / `IsSlimSuit` (the save's `suit`, `Default` in all 1,866 reference entries, `Slim` names the slim figure `[H]`), `CrewFigureLibrary.Model/CreatePortrait(..., slim)` reading `slimSuitIVAMale/Female`; the room's figure uses it. `iva-spaces` seats a third of its figures in the slim rig: they build (100 and 99 nodes, 69 and 41 clips), 0 problems. | done |

## Decisions and what is not done

- **Overlay frame (`OverlayMasks`)**: not reproduced, by decision. Those models are the original's picture-in-picture frame and depth masks of its separate interior camera; this head draws the room into the one world (docs/32 section 6), where a frame would only cover the view. Recorded in the stub as a choice, no longer a gap.
- **Light maps**: no material of the rooms was found to bind a light map by a property the reader exposes, so there is nothing to map `[H]`; the cockpit's lightmap picture read as the colour map stays as plan 403 left it.
- **Slim suit on the walking figure, the crew window tiles and EVA**: the walking prefabs (`kerbalEVA_SlimSuit*`) and `CrewPortraitTile` still use the default suit; there is no UI to choose a suit, only the save's `suit = Slim`.
- **Other rooms** (a neighbouring part's room through a window, the room of another craft): not done. It means building rooms nobody sits in and hiding hulls for a view; it needs a cost decision (the room costs 66 to 117 ms the first time). Left open.
- **The five unbound clips, the seven type-95 animator values, the quaternion order** (`docs/30` section 9): analysis work on the bundle, not touched.

## Verification

Sim `CrewSuitTests` (2). Harness `iva-spaces`: 23 rooms, `problems` empty, `normalMapsTotal` 30, slim figures built; picture of `mk2CockpitStandardInternals` read by eye (panel relief, no broken surfaces). Quick tier and build: see the commit. Pictures show install content and are not committed.
