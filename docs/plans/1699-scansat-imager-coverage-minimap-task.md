# Task 1699: imager coverage layer and the small map's icon button

- [x] `ScanBits.VisualHiRes`, `ScanMapLayer.Imager`, `ScanMapCoverage.Imager` (snapshot and signature), `ScanMapPalette.Imaged`, renderer and zoomed detail case.
- [x] Big map: fifth layer, coverage line with the percent, status without a "no surface data" line for it; strings in seven languages (`#PERI_scan_imager`, `#PERI_scan_imager_stats`).
- [x] Small map: no rail button; the big map's icon button (tooltip `#PERI_tool_mini_map_tip`) opens it; `ToolRail.HasButton`; `SetOpen` tolerates a tool with no button; `#PERI_tool_mini_map` (the rail label, now unused) removed from the seven languages.
- [x] Tests: `ImagerBitIsTheDataLayersVisualHiRes`, `ImagerLayerIsOneFlatColourOnItsCoveredCellsOnly`, `ImagerCoverageChangesTheRebuildSignature`.
- [x] Harness `map -site orbit` scanmap phase: a fourth fixture scanner (VisualHiRes, 4 degrees); the imager layer in the layer loop with its pixel check and coverage text; the small map step opens from the big map's button and checks the rail lists none.
- [x] Harness `map -site orbit`, `PERIAPSIS_MAP_PHASE=scanmap`, 1600x900, `--max-fps 30`, `--audio-driver Dummy`, own install copy: `failures: []`, `pass: true`. The imager layer: 4080 sampled pixels, 2373 shown, 0 wrong; its text `Imager 58.6 % covered` (fixture). The big map's icon button opens the small map (tooltip checked); the rail lists none.
- [x] Quick tier: `Passed!` for Data (1349), ModHost.Native (48) and Sim (6151, 1 skipped), 0 failed; no `warning CS` in the output; the godot head builds with 0 warnings.
- [ ] Squash-merge to `experimental-native-modssupport` and push.
