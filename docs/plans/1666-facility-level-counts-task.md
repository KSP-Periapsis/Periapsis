# 1666 task: per-building facility level counts

Plan: `1666-facility-level-counts.md`. Branch `1666-custombarnkit-levels` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] `FacilityPrices.LevelCount` (per building, stock 3), `Of(costs, levelCounts)`, `FromStockLevel`/`ToStockLevel`.
- [x] `FacilityLimitsTable.For` clamps to the building's highest row.
- [x] `FacilityLevels.MaxLevelOf`, `StockLevelOf`; every clamp, `IsMaxLevel`, `NextLimitsOf`, the stored tier and the debug overrides per building.
- [x] Callers: the hub's info panel and hover ("Level n of N"), EVA/map-lock "needed level" searches, the debug "all to top" and level picker, DSN
  level outside a career, models/markers/biomes/editor tier and contract configs on `StockLevelOf`.
- [x] Port: every level of a node is a career level; stock keys the node leaves out stretched over the count; the level count set on the prices.
- [x] Tests: `FacilityLevelSourceTests` (fixture updated: the four-level runway now reads 1, 2, 3, 4; stock three levels walk and stop; a four-level
  tracking station walks 1 to 4 with the config's prices, DSN range and unlock).
- [x] Harness `career-ui` records each building's level count and the tracking station's panel line, and photographs that panel.

## Runs
- Quick tier (install set): Data **1,332/1,332**, ModHost **36/36**, Sim **6,081/6,082** (1 skipped).
- Targeted (facility, CommNet, manoeuvre gate, mission control, resource transfer, career modes, blackout classes, install-backed included): **428/428**.
- Harness `career-ui` at 1280x720 on a fresh copy of the mod pack (`--max-fps 30`, `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, temp saves and
  settings): passed, exit 0, failures 0; `facilityLevelCounts` TrackingStation **4**, the other eight 3; the tracking station's panel reads
  "Level 1 of 4" with the next level's DSN 50 Gm and its price (`career-ui-facility-panel-tracking-1280x720.png`).
- `--no-incremental`: `Periapsis.sln` and Godot: 0 warnings.
- Not run: `modhost/Tests/CustomBarnKitAgreementTests` (needs the mod corpus; expected to differ at the station's level 2, see the plan's Outcome);
  an upgrade walk in the head to level 4 (covered by `FacilityLevelSourceTests` only); the other `career-ui` resolutions.
