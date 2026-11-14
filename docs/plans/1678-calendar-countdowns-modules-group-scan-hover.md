# Plan 1678: one calendar for every countdown, the part window's module group, the scan map's hover readout and biome legend

**Status:** done. **Fixes:** owner reports while playing (2026-11-14): (1) the navball's burn readout showed a far node as `T-7775:ss` (minutes and seconds, no days) while the delta-v and transfer windows showed the same node as `5d 9h`; (2) the part window's module list should be its own group, folded by default; (3) the SCANsat scan map gives no way to tell which biome is which.

## 1. One calendar formatter

**Diagnosis.** Four formatters wrote a span of time: `HudText.FormatDuration` (`m:ss.s`, no hours or days: the navball's `T-` readout and the burn bar), `HudText.FormatSpan` (manoeuvre list, alarms, pad-launch windows, target approach, tracking station), `FlightToolText.WaitTime` and `FlightToolText.Countdown` (transfer, correction, encounter/escape labels, the map's closest-approach badge), and `AlarmTexts.FormatEditable`/`ParseSpan`. All but the first counted **24-hour days** (a hard-coded `86400`). That was not a setting: no settings file, option or session field names a 24-hour day, and the rest of the game (the date line `TrackingStationModel.FormatUniversalTime`, `ContractTuning.DaySeconds`, `StrategyTuning.DaySeconds`, `ScienceLabRules.DaySeconds`, the contract pack's `ExprValues.DefaultDaySeconds`) uses the home world's **6-hour day** and 426-day year. So `7775 min` read `5d 9h` in the windows and is `21d 3h` in the game's calendar. The 24-hour days were a bug.

**Change.** `sim/Time/GameCalendar.cs`: `DaySeconds` 21600, `DaysPerYear` 426, `Span(seconds, tenthsUnderMinute)` (the two largest units: `1y 23d`, `5d 3h`, `2h 05m`, `3m 05s`, `42s`; `12.3s` under a minute when asked), `Countdown` (`T-` + span), `UnitSeconds` (y/d/h/m/s for typed spans). `HudText.FormatDuration` (tenths under a minute), `HudText.FormatSpan`, `FlightToolText.WaitTime` and `FlightToolText.Countdown` are now that one formatter; `AlarmTexts.FormatEditable` writes and `ParseSpan` reads years and calendar days; `TrackingStationModel.DaySeconds`/`DaysPerYear` are the calendar's constants. The burn durations follow too (`(22.2s)`, `(1m 20s)` instead of `(1:20.0)`).

## 2. The module group of the part window

`PartWindowModel.ModulesSection`: the "inert modules" line (plan 663) and every plugin module readout (plan 1397: a mod's module fields) go into it; `PartWindow` draws it as a `UiKit.CollapsibleSection` titled `#PERI_part_modules`, folded by default (state kept across rebuilds like the other groups). No stock part has either kind of row (a census of the install's part catalogue: 0 parts with unsupported modules; no core plugin modules, ADR-019), so the harness shows it with fixture rows.

## 3. Scan map hover readout and biome legend

`DemoFreePlaySession.ScanMapProbe(body, lat, lon)` (geodetic degrees, as the map draws): the biome where the biome scan covered the cell, the height where either altimetry scan did (elevation-convention longitude for the coverage and the samplers, as the picture uses). `ScanMapProbeText.Lines` writes position, biome, altitude (`#PERI_scan_probe_pos`, `_biome`, `_alt`, seven languages). `ScanMapCanvas` keeps the cursor point (`HoverAt`, `BodyPointOf`, `HoverLines`), asks again on every refresh (coverage or layout change) and draws the readout in a box beside the cursor. `DemoFreePlaySession.ScanMapLegend(body)` lists the body's biomes with their map colours; the window shows them as swatches under the map while the biome layer is up. The globe scan layer (`MapView.ScanOverlay`) has no readout: picking a point on the 3D globe needs a ray-body cast through the map camera, not cheap enough for this plan.

## Outcome

- `GameCalendarTests` (12 cases) and `ScanMapProbeTests` (2) new; `HudTextTests`, `FlightToolRules286Tests`, `ManoeuvreEditing270Tests`, `AlarmClockTests` updated to the calendar (each old expectation was a 24-hour day or `m:ss.s`). Targeted classes 194 of 194.
- Harness `map` with `PERIAPSIS_MAP_PHASE=scanmap`: new check, the readout over a cell the biome and high-resolution altimetry scans covered reads `Lat 13.5°  Lon 37.5°`, `Biome: Highlands`, `Altitude: 1,852 m` and the legend lists the body's 11 biomes in map order; failures 0 (`scanmap-biome-hover.png`).
- Harness `partwindow`: new steps, the Modules group exists, is folded (`+ MODULES`) and unfolds on a click (`partwindow-modules-folded.png`, `-unfolded.png`); all checks pass.
- Harness `manoeuvre`: failures 0; the navball readout reads `T-14m 59s (22.2s)`, the same as the manoeuvre panel row (`manoeuvre-hold.png`).
- Quick tier: Data 1,346 of 1,346, Sim 6,111 of 6,112 (1 skipped).
- Build 0 warnings (`Periapsis.sln --no-incremental`, `godot/`).
