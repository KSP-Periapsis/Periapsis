# 1435-coast-outline-through-water: no dark outline along far coasts and the horizon

**Fixes:** owner report 2026-11-03: looking over deep water at land above sea level from the home planet (about 10 km up over the launch site, looking east and somewhat north), a black outline shows along the land, even from far away.

## Cause (measured)

`PERIAPSIS_NO_WATER=1` removed the line, so it came from the sea-level water shader (`WaterShader`). A debug output of `FRONT_FACING` (red back face, green front face) showed the one to two pixel dark band along every distant coast and the limb was entirely **back faces**: the sea draws with `cull_disabled` and, being transparent, writes no depth, so the far side of the sea (beyond the horizon of the coarse sphere) is not hidden by the near side. Where the near side's last pixels end at the silhouette, those back faces are the last thing drawn and take plan 709's "sea seen from below" branch (a dark ceiling colour, alpha 0.88).

## Fix

The ceiling branch runs only when the camera is under the sea. `UnderwaterView` (which already decides that) sets the global shader parameter `water_under` (`WaterShader.SetCameraUnder`); with it 0 a back face is discarded. Above the sea the outline is gone (pixel check along the limb: the dark run is replaced by the hazed sea colour); a camera under the sea is unchanged (the veil still shows).

## Harness

`PERIAPSIS_COAST_VIEWS="name:eastKm,northKm,upKm:lookEastKm,lookNorthKm,lookUpKm;..."` with `-harness terrain` takes `coast-<name>.png` pictures from positions given relative to the pad (`Scripts/Harness/Terrain/TerrainCheck.cs`). Use `-sun-elevation 80`, `PERIAPSIS_HUD=off`.

Pictures (scratchpad, not committed): before `o/q2/coast-{a,c,d}.png`, after `o/after/coast-{a,c,d}.png`, zoomed limb `o/q2/zc.png` / `o/after/zc.png`.
