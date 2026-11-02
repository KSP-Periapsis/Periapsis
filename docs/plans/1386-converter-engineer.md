# 1386: the engineer on ore converters

**Status:** done, 2026-11-02.

## Goal

Plans 1383 and 1385 gave drills the engineer multiplier m. Ore converters (the large and small ISRU converters) ran at full listed rate with no engineer and scaled only their outputs by T.

## Source `[P]`

Wiki, Convert-O-Tron 250 (owner-read 2026-11-02): no crew gives 5 % of the listed rate; the highest-level engineer aboard gives 25/45/65/85/105/125 % for levels 0 to 5; the effective rate (T x m) "affects energy, ore consumption, and fuel production"; heat is 200 kW per running conversion whatever the staffing.

## Change

- `ConverterRun` gains `EngineerMultiplier` (default 1). `ResourceConverterSystem.Step` uses `load = Efficiency x EngineerMultiplier` on every input and output (the earlier reading scaled outputs by T only). A load of 0 takes and makes nothing.
- `RunningConverters` gives m (`DrillEngineer.Multiplier(BestEngineerLevel)`) to modules with a `ThermalEfficiency` curve; fuel cells keep 1.
- `GetConversionStatuses` (the part window) shows T x m rates on both sides.
- Heat is unchanged: load 1 per running conversion. Relabelled `[P]` in `25` §10.1; `25` §10, §10.2 record the earlier reading and why it changed. `DrillEngineer` keeps its name (diff kept small).
- Q-25-coreheat gets a converter note.

## Tests

`ConverterEngineerTests` (fast): no crew 5 %, level 5 maximum rate of three recipes (112.5 EC/s, 1.6875 LF/s, 2.0625 Ox/s), T scales the inputs, heat independent of the engineer (session). Existing converter tests use entries without a thermal curve (m = 1) and needed no change.
