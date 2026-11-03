# 1438: a static solar panel reads 9 % in full sun

Owner report 2026-11-03: the static panel "OX-STAT-XL" faces the sun and its part window says 9 % sun; six "OX-4L 1x6" panels on the same craft read 100 %.

## Cause

The two parts are not alike in kind. The OX-4L 1x6 tracks the sun (its facing is derived through `CraftAssembly.PartAxisToBody`, the same map the drawing uses, and the panel is turned to
the sun), so its reading cannot depend on how it sits. A fixed panel (`isTracking = false`: the stock OX-STAT and OX-STAT-XL, 2 of the 11 stock panels) took its facing as the X mirror of
the part's +Z (`Mirror(R * Z)`), without the assembly-to-body change of basis (assembly +Z is body -Y, +Y is body +Z). A panel mounted facing out along assembly +X or -X (the case plan 077 measured)
came out right; one facing along assembly +Z or -Z was computed to face body up or down while it is drawn facing along -Y or +Y, so a sun on the drawn face read near 0 to 9 %.

Both stock fixed models face their cells along model +Z (the `suncatcher` transform's forward is +Z in both; the XL's cell meshes are flat in the plane normal to +Z after the object rotation), so
the part-frame facing itself (`DefaultPanelFacingLocal`) was right; only the map was wrong.

## Change

`EcPoolSnapshot.Build`, `WithPartPoses` and `FanToBody`: a fixed panel's facing (and a curved panel's fan) goes through `CraftAssembly.PartAxisToBody` like a tracking one. One rule, no per-part case.

## Tests

`FixedPanelFacingTests`: a synthetic fixed panel at six orientations, and every stock fixed panel (2 of 11 stock panel entries, 6 orientations each): with the sun along the drawn face the reading is 100 %.
Before/after in the task doc.
