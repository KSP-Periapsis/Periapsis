# 176 task — antisymmetric control-surface response

Read `docs/plans/176-surface-response-sign.md` first for the diagnosis. Read `AGENTS.md` (C# 9 in `unity/`, no `==` on
floats, no trademarks).

## Context files

- `sim/Aero/ControlSurfaces.cs`: `ControlSurfaceState`, `FullDeflectionResponse`, `Measure`, `Advance`
- `sim/Physics/FlightSession.cs` around `ControlSurfaces.Measure` / `ControlSurfaces.Advance` (~line 730–840)
- `sim/Presentation/DemoFreePlaySession.cs`: `ControlSurfaceReadout`, `ControlSurfaceDeflectionsRadians` (~line 380–411)
- `tests/Periapsis.Sim.Tests/ControlSurfaces112M2Tests.cs`: fixtures (`Elevon`, `Tail`, `PositiveAoaVelocity`, the frame
  note in the class summary)
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`: `TakeoffReport` (~line 4239), `DescribeAero` (~line 1898),
  `DescribeContacts`, `TryGround`, `WithRates`

## Block M1 — harness readouts (no behaviour change)

1. `ControlSurfaceState` keeps the `ControlSurfaceAuthority` passed to the last `Advance` (null when none), as a public
   read-only property. `Reset` clears it.
2. `DemoFreePlaySession` exposes it read-only, next to `ControlSurfaceReadout`.
3. `PeriapsisHarness.DescribeControlSurfaces()`: one line per surface: part instance id, response in control axes
   (pitch, yaw, roll; N·m, F0), signs (e.g. `P- Y0 R+`), current deflection in degrees. Then the last command. The
   result says "no surfaces / no airflow" when the authority is null. Format with `InvariantCulture`.
4. `PeriapsisHarness.GroundRollReport(double seconds, double throttle, double pitchAfterSpeed, double pitchInput)`: the
   same stepping as `TakeoffReport` (dt 0.02, row every 0.5 s). Each row adds, for each contact readout, a short id
   (last 4 chars of the part id) and load in kN. It also adds the body angular velocity (pitch, yaw, roll; rad/s, in
   the control frame, the way `AxisResponseReport` computes it) and the ground sideslip in degrees: the angle between
   the nose's ground-plane heading and the ground-velocity direction. Reuse helpers rather than duplicating. Add an
   XML doc comment naming plan 176.
5. `docs/TESTING.md` §2 table: one row for each new method.

C# 9 only in `unity/`. Then run `dotnet build Periapsis.sln` and `powershell -File unity/sync-plugins.ps1`.

## Block M2 — the fix

1. `FullDeflectionResponse`: return half of (torque at `+RangeRadians` minus torque at `−RangeRadians`), and drop the
   neutral sample. Update its XML doc to say why: the deflection drag is even in the deflection and must not decide
   the axes (plan 176). Update the `ControlSurfaces` remarks paragraph that says "torque change ... of a full positive
   deflection" to match.
2. New `tests/Periapsis.Sim.Tests/ControlSurfaces176Tests.cs`, using the existing fixtures (make them `internal` if
   needed):
   - A rudder-like surface (normal axis X, like `Tail()`'s rudder) on the centreline, **above** the CoM (y = +1.5),
     behind it (z = −4), flow along +Z at 150 m/s. It takes part in yaw and **not** in pitch (sign X == 0). Before
     the fix it joins pitch; check that, and say so in the report.
   - An elevator behind the CoM keeps pitch sign −1 (as in `ControlSurfaces112M2Tests`).
   - Oddness: for every surface in `Tail()` plus the raised rudder, `FullDeflectionResponse` equals minus the response
     you get by sampling −range minus +range. Compute the latter in the test from `VesselAeroSampler.SampleLiftingSurface`
     directly, not by calling the method under test.
3. Existing tests whose assertions encoded the old even term (plan 171's comments in
   `ControlSurfaces112M2Tests`: "tilt drag adds a yaw sign") may now see 0. Update each with a one-line comment citing
   plan 176. Do not loosen any other assertion. Report every test you changed and why.
4. `dotnet test Periapsis.sln`: all green. Then `powershell -File unity/sync-plugins.ps1`.

## Acceptance

- [x] M1: both harness methods compile as C# 9; `dotnet build` clean; plugins synced
- [x] M2: raised-rudder test fails on the old code and passes on the new
- [x] M2: full suite green; changed tests listed with reasons
- [x] M3 (parent does it live): table in the plan's Verification

**Stop before committing.** Report the files changed and the test counts.
