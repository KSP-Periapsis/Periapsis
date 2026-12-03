# Plan 1699: the imager's coverage as a layer of the scan map; the small scan map opens from the big one

**Status:** done; squash-merged to `experimental-native-modssupport` by the commit that adds this file (see the task doc for the verification list). **Fixes:** owner request (2026-11-15): SCANsat's visual scan type (the High Resolution Imager's sensor) was not in `ScanBits`, so the imager's coverage was recorded by the session but never shown; the small scan map had a tool-rail button of its own.

## 1. The imager's coverage

**Diagnosis.** The SCANsat module already turns a part's `sensorType` into a `ScannerSpec` with its bits (`ScanSatModuleDefinition.ReadSpec`), and `ScanPass` marks every bit of the spec on the same 360 by 180 coverage grid as the other types. The imager's bit is `VisualHiRes` = 64 (`data/Parts/Modules/ScanTypes.cs`, plan 1402). `ScanBits` (the sim's copy of the bits the big map reads) had no entry for it, so the map never looked at the 64 map and the layer did not exist.

**Change.**
- `sim/Scanning/ScanBigMap.cs`: `ScanBits.VisualHiRes = 64`; `ScanMapLayer.Imager`; `ScanMapCoverage.Imager` (a snapshot of the 64 map, taken with the others) and the rebuild signature counts it; `ScanMapPalette.Imaged` is one flat colour; `ScanMapRenderer.Draw` paints covered cells with it and nothing else. No imagery: the layer uses no ground data.
- `sim/Scanning/ScanMapDetail.cs`: the same colour in the zoomed (hi-def) picture.
- `godot/Scripts/Ui/ScanMapWindow.cs`: the layer is a fifth segment of the layer row. Its coverage line is `Imager <percent> % covered` (`#PERI_scan_imager_stats`), its status never says "no surface data".
- Strings: `#PERI_scan_imager` (layer name) and `#PERI_scan_imager_stats` in the seven language files (`data/Strings/*.cfg`). The translations are ours and need a native check.

**Not changed (on purpose).** The CSV export lists the cells any of the five scans covered; the imager's cells are not a column there. The 3D body overlay (`MapView.ScanOverlay`) and the small map have no imager layer. The mod's experiment (`SCANsatVisual`, plan 1402) already reads the same bit.

## 2. The small scan map opens from the big one

**Change.** The rail no longer has a small-map button (`ToolRail` lost its entry; `ToolRail.HasButton` is new and `SetOpen` ignores an id with no button). The big map has an icon button (`ScanOpenSmallMap`, the small map's rail glyph, tooltip `#PERI_tool_mini_map_tip`) beside the layer row. `ScanMapWindow.OpenSmallMap` is set by the head to toggle the small window; a screen without a small map (the tracking station) leaves it null and the button hidden.

## 3. Verification

Quick tier, the new sim tests (`ScanBigMapTests`: the bit equals the data layer's, one flat colour on the covered cells only, the rebuild signature), and `-harness map -site orbit` with `PERIAPSIS_MAP_PHASE=scanmap`: the imager layer's pixels agree with the session's coverage, its coverage text reads `Imager <percent> % covered`, the rail lists no small-map button, and the big map's icon button with the right tooltip opens the small map. See the task doc for the numbers.
