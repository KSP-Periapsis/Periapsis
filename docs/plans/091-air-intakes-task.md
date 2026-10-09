# 091 task — air intakes feed jet engines

Read `docs/plans/091-air-intakes.md` for full context, including the corpus census and the `[H]` labels. Also read
before writing code:

- `AGENTS.md` (hard rules; mass units table; "Writing a flight test"; epsilon comparisons)
- `docs/04-specification-standard.md` (confidence labels) and `docs/09-simulation-core.md` around the resource table
  (~988-1022) where `IntakeAir` is listed
- `sim/Craft/StockEngineSpec.cs`, `sim/Craft/DemoEngineModule.cs` (`TryParseStockEngine`, `BuildPropellantMix`,
  `ElectricChargePerKg`)
- `sim/Craft/ActiveEngines.cs` (`BuildThruster`, thruster groups, `FeedTankIndices`, `IsGroupLive`, `LiveGroups`)
- `sim/Resources/SimpleThruster.cs`, `sim/Resources/ResourceInventory.cs` (mix drain, `MixBurnTimeAvailable`)
- `sim/Physics/PoweredPhysics.cs` (`StepWithThrusterAttitude`, `CombineGroups`, `SamplePressureAtm`)
- `sim/Curves/HermiteCurve.cs`; `sim/Aero/AtmosphereSource.cs`, `StockAtmosphere.cs`, `AtmosphereSample.cs`
- `sim/Presentation/DemoFreePlaySession.cs`: the powered step (~4040-4300), `StepElectrical` and `RebuildEcSnapshot`
  (the per-step generation pattern to mirror), and where `_thruster` / thruster groups are rebuilt
- Tests to copy: `StockEngineSpecTests.cs`, `PropellantMixTests.cs`, `ActiveEnginesTests.cs`, `IonEngine082Tests.cs`,
  `ElectricalSystem076Tests.cs`, `ControlFrame089Tests.cs` (SPH-like runway fixture)
- `docs/analysis-tools/intakecensus.py` and its output in the plan

## Block 1 — census tool + parsers (milestone 1)

- `docs/analysis-tools/intakecensus.py` is already in place. Do not change it.
- Parse `ModuleResourceIntake` into a new spec (sim-side beside `StockEngineSpec` is fine): `ResourceName` (default
  `IntakeAir`), `Area`, `IntakeSpeed`, optional `MachCurve` (`HermiteCurve`). Static `TryParse(PartDefinition, out …)`.
- `StockEngineSpec` gains `VelCurve`, `AtmCurve` (`HermiteCurve?`), `UseVelCurve`, `UseAtmCurve`, and each
  propellant's `IgnoreForIsp`. Parse `True`/`true`. Keep every existing field and behaviour.
- Tests: cfg-text parser tests for both (values from the census: e.g. `turboFanEngine` velCurve key 0.72 → 1.716,
  atmCurve key 0.16 → 0.5; `shockConeIntake` area 0.0075, intakeSpeed 5, no machCurve; `CircularIntake` machCurve 1.5
  → 0.9). A corpus test (skipped without an install, like existing corpus tests): over the part catalogue, 12/12 parts
  with `ModuleResourceIntake` parse, and 7/7 engine modules with an `IntakeAir` propellant parse with both curves and
  `IgnoreForIsp` true on `IntakeAir`.
- `dotnet test Periapsis.sln` green. **Stop and report.**

## Block 2 — fuel flow and jet thrust curves (milestone 2)

- `ignoreForIsp` `[P]`: in `BuildThruster` / `BuildPropellantMix` / the thruster-group mass flow, `ṁ = F / (Isp · g₀)`
  is the mass flow of the **non-ignored** propellants only; each ignored propellant is added at its volume ratio
  relative to them (units × density). The mix fractions and total `ṁ` follow. Rockets (no ignored propellant) must be
  bit-for-bit unchanged — assert an existing rocket mix and `ṁ` are identical.
- Jet thrust `[H]`: a per-group scale `velCurve(Mach) · atmCurve(ρ/ρ₀)` (each factor only when its `use…` flag is set),
  applied where group thrust/flow are evaluated in `PoweredPhysics` (Isp fixed, so flow scales with thrust). ρ from
  the atmosphere sample at the vessel; ρ₀ = the atmosphere's sea-level density; Mach = surface-relative airspeed /
  speed of sound, `√(1.4 · 287 · T)` with T from the sample, else 340 m/s. Vacuum (no atmosphere) → ρ = 0 → a jet with
  `useAtmCurve` gives zero thrust. Clamp the curve inputs to the curve's key range.
- Tests: turbofan at full throttle burns LiquidFuel at `F/(Isp·g₀)` kg/s and IntakeAir at 8× that in units; a rocket
  (LV-T45-like) unchanged; scale at the cfg keys equals the cfg values (independent truth); zero density → zero jet
  thrust.
- `dotnet test Periapsis.sln` green. **Stop and report.**

## Block 3 — intake production (milestone 3)

- New `sim/Resources/IntakeAir.cs` (static, pure): given the intake entries (part tank index, area, intakeSpeed,
  machCurve), ρ, airspeed, Mach and `dt`, return the inventory with each intake's own `IntakeAir` tank raised by
  `K · area · ρ · (airspeed + intakeSpeed) · machCurve(Mach) · dt` units (machCurve 1 when absent; inputs clamped to its
  key range), capped at `MaxAmount`. `K = 120` as a named constant with an XML doc giving the `[H]` label and the
  derivation from the plan. Zero density → nothing.
- Oxygen: check the body data for an oxygen flag (grep the body/atmosphere config). If present, no production without
  oxygen. If absent, document "every atmosphere treated as breathable [H]" in the code and the report.
- Session: build an intake snapshot when the primary's part list changes (like the EC snapshot); each powered step,
  **before** `AdvancePowered`, produce air into the inventory the step will use and write it back the same way the
  inventory is written back today. Also produce while landed/coasting in the atmosphere (any step path that runs
  physics for the primary), so a plane at rest on the runway accumulates air.
- Feed scope: `IntakeAir` is `ALL_VESSEL` — an engine group may draw it from any `IntakeAir` tank on the vessel, not
  only its feed section. Smallest change in `ActiveEngines` feed-tank selection; other resources unchanged.
- `UnlimitedPropellant`: make it also keep `IntakeAir` topped up (so the harness can isolate thrust from supply), or say
  why not.
- Tests: production zero in vacuum and at ρ = 0; proportional to area and to (v + intakeSpeed); capped. Session: an
  SPH-like jet fixture (`ControlFrame089Tests` style, with a parsed turbofan + shock-cone intake cfg using census
  values and stock densities) at full throttle on the runway keeps thrust for 60 s; the same craft placed in vacuum
  (or at 60 km) has zero thrust.
- Add the intake/jet rules to `docs/09-simulation-core.md` next to the `IntakeAir` row, with `[P]`/`[H]` labels and a
  pointer to plan 091.
- `dotnet test Periapsis.sln` green; sync plugins. **Stop and report.**

## Block 4 — harness (milestone 4)

- `PeriapsisHarness.DescribeIntakes()`: per intake part: area, intakeSpeed, current production units/s, tank
  amount/capacity; totals: production vs the active jets' air demand, current jet thrust scale (vel, atm, Mach, ρ/ρ₀).
- `PeriapsisHarness.ClimbReport(double seconds, double pitchDegrees)`: hold full throttle, use SAS-free pitch input to
  hold roughly the given flight-path pitch (simple proportional on navball pitch is fine), step synchronously, log every
  2 s: altitude, airspeed, Mach, thrust, IntakeAir supply/demand, LiquidFuel left.
- C# 9 only; grep for lines starting with `"`; offline compile per AGENTS.md. **Stop and report.**

## Acceptance

- [x] 12/12 intakes and 7/7 jet modules parse (corpus test)
- [x] Turbofan burns fuel at F/(Isp·g₀) and air at 8× in units; rockets unchanged
- [x] Jet thrust scale equals cfg curve values at their keys; zero in vacuum
- [x] Production zero in vacuum, proportional to area and speed, capped
- [x] Jet fixture keeps thrust for 60 s on the runway
- [x] `dotnet test` green; harness compiles
- [x] Live: `Aeris 4A` takes off and climbs (to 10.0 km)
- [ ] Live: the altitude where thrust fades — not reached; the plane stalled near 10 km first (known-bugs)

## Notes

- Never compare doubles with `==`. Mass: tonnes in config, kg in sim (`MassUnits`).
- No trademarks in prose or identifiers (`docs/06-terminology.md`); cfg strings like `IntakeAir` are byte-matched
  literals and fine.
- Do not commit. Nothing outside the repo.
