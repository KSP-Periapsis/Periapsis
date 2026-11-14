# Plan 1658 task

Offer a correction node in the Transfer tool when the craft's coasting path already passes near the planned-to body before the next window: detection rule, burn place by measured
delta-v, a solver that reaches an encounter with the wanted periapsis, a visible option in the panel (seven languages).

Verify: `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental` (0 warnings), quick tier (two `Passed!` lines), `TransferCorrectionTests`,
`PERIAPSIS_MAP_PHASE=correction -harness map -site orbit --resolution 1600x900`.

## Outcome

- `TransferCorrectionTests` (7, quick tier, about 20 to 70 ms each). The owner's case in the test system (inner planet sphere 9,600 km, orbit 5.26e9 m): closest approach found at
  186,000 km, 16.00 days ahead (offer radius 263,000 km). Correction: burn at 1.6 days (10 percent of the coast), **177.6 m/s** (prograde -177.6, radial -0.3), drawn periapsis
  274 km from the centre (wanted 275 km, 24 km above the surface), solved in 22 ms. 61,000 km miss: 46.3 m/s; 186,000 km plus 20,000 km out of plane: 181.5 m/s (normal -36.7);
  150,000 km on the inner side: 79.0 m/s. Burn place on the owner's case: 177.6 / 185.5 / 202.3 / 215.4 / 245.5 / 297.1 m/s at 10 / 20 / 33 / 40 / 50 / 60 percent.
- `PERIAPSIS_MAP_PHASE=correction -harness map -site orbit` (stock bodies, 1600x900, low quality, `--max-fps 30`, temp saves and settings): `failures: []`. Offer shown
  ("Closest approach 184.52 Mm in 16d 1h", option on); Plan added one correction node at +1d 14h, **143.8 m/s** (prograde -133.2, radial -54.2); the sim's chained path after it
  enters the innermost planet's sphere (9,647 km) with periapsis 274,568 m from the centre (24.6 km above the surface), the same as the planner's number.
  `transfer-correction.png` (the panel with the option and the result), `transfer-correction-encounter.png` (Encounter, Pe 24,568 m and Escape markers about the planet).
- Quick tier: Data 1342 passed, Sim 6089 passed (1 skipped). Targeted Transfer/Hohmann/Encounter/strings tests with the install: 202 passed.
- 0 warnings on both `--no-incremental` builds.

Not verified: a play session on the owner's own save (the harness places a near-miss path of the same size, not the owner's); the case where the fresh window's departure comes before
the near miss is covered only by `Offers` with a given departure, not through the session; a craft that is still inside the home body's sphere gets no offer (by design, the
correction is for the path about the star or the planet the target orbits).
