# 231-high-q-breakup.md — Investigation: the Aeris 4A at Mach 3+

**Status:** DONE (2026-10-14), investigation only, no fix. The findings are in known-bugs ("Plane departs in pitch at
Mach 3+"). The "breaks apart at high q" hypothesis is refuted: the debris came from a harness run that flew into the
ground. The real defect is static pitch instability: a pitch-moment slope of +11 kN·m/deg at 1,050 m/s, insensitive
to fuel load.

Harness added:
- `LevelFlightReport(…, rowEvery)` with pitch input, integral trim and pitch rate columns.
- `SetPropellantFraction(fraction, resource)`.
