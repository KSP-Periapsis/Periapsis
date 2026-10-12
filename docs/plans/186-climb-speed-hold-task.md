# 186 task — airspeed hold in FlightPathClimbReport

Read `docs/plans/186-climb-speed-hold.md`, `AGENTS.md` (C# 9 in `unity/`).
In `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`, `FlightPathClimbReport` (~line 2569): add the optional last
parameter `double maxAirspeed = double.NaN`. When it is not NaN, the throttle each step is
`clamp((maxAirspeed * 1.1 - airspeed) / (maxAirspeed * 0.1), 0, 1)`; otherwise 1 as now. Use the same airspeed the
rows already print. Pass that throttle wherever the method sets controls today. Add `thr X.XX` to each row. Add to
the summary: max altitude, and airspeed / AoA at the end. Update the XML doc and the `docs/TESTING.md` row. Existing
calls must behave exactly as before. Compile-check per `AGENTS.md` ("Compile-checking without the Editor"). Do not
commit; report the diff summary.

- [x] parameter, law, columns
- [x] default behaviour unchanged
