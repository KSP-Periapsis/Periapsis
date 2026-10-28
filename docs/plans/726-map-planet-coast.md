# 726 Tracking station: coasts of the map-scale planet, and the name at close zoom

**Status:** DONE (2026-10-28).
**Fixes:** known-bugs entry "Tracking station: blue crosses and blotches of sea in the home planet's inland desert" (deleted from the list), and the owner's report that the planet's name shows in the middle of the screen at close zoom (plan 725 could not reproduce it).

## Causes
- Coasts. The globe (and the terrain's far map colour) read the home body's colour map through `map_deoutline` (plan 389), which takes the least cyan of the pixel and four neighbours 1.5 and 3 texels away along the axes, with the offset never under one texel. Magnified (a texel is 15 px at the closest body zoom) that is a per-pixel choice among four taps: a lone dark texel spread into a plus of dashes (the crosses, sea or land), the coast became a staircase, and the choice flipped by position (rows of rectangles).
- Name. Plan 725's sweep ran at 1152 px wide, where a focused body's disc edge (centre + radius) passes the 120 px margin before the disc is large. On a wide view (1924 x 1110) a disc of 280 to 840 px radius still had its edge inside the margin, so the focused body kept its name, over the middle of the planet. Plan 705's size rule applied to hover only.

## Change
- `GlobeShader.DeOutlineChunk`: while the map is magnified (footprint under 0.8 texel) the outline is taken out of each of the four texels around the point (least cyan of the 3x3 ring, only when clearly more cyan; one or two texels of sea in a ring of land, or the reverse, take the ring's other kind) and the four are blended as the filter would, so no neighbour is picked by position. From 0.8 to 1.6 texels it blends to the old four-tap rule, which stays for minified views.
- `MapView.Station.PlaceBodyName`: no name when `MapCameraRules.HoverNameAllowed` is false, focused or not.

## Harness
`-harness tracking` (run at 2000x1110): `CoastShot` aims at three places (a map lake, and the owner's coordinates in both longitude conventions), zooms to the closest, writes `tracking-coast-*.png`, counts sea specks (separate sea patches under 40 px across, `seaSpecks`; fails above 6) and checks the name is not shown with a disc over 25 % of the view height. `ZoomSweep` fails on the same rule. Specks before: 1, 2, 11; after: 0, 1, 3. Before the label fix the sweep failed at a 400 px disc ("Kerbin" shown).
Pictures: before `C:/tmp/w726o/b3/tracking-coast-owner-1924x1110.png` (crosses and dashes), after `C:/tmp/w726o/a3/tracking-coast-owner-1924x1110.png`.

## Not done
The sea/land edge still comes from the colour map's resolution (about 15 px a texel at the closest zoom), now blended smoothly; following the height map there would need the elevation map in the globe shader. The harness views are in shade (the aim is at night-side ground), so small patches of real map sea remain visible.
