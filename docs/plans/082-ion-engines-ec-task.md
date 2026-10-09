# 082 task — ion engines burn xenon and electric charge

Read `docs/plans/082-ion-engines-ec.md` first (the formula and expected numbers are there). Follow `AGENTS.md`:
stay inside the repo (the install only through `KspCorpus` in tests and through the game), C# 9 under
`unity/Assets`, no `==` on floats, mass units per the table in `AGENTS.md` (kg in the sim, kg/unit densities), no
trademarks. Branch `082-ion-engines-ec` is checked out. **Do not commit.**

## Context to read

- `sim/Craft/DemoEngineModule.cs` (`TryParseStockEngine`, `TryCreateStockThruster`, `BuildPropellantMix`)
- `sim/Resources/SimpleThruster.cs`, `sim/Craft/ActiveEngines.cs` (`BuildThruster`, groups, `LiveGroups`)
- `sim/Physics/PoweredPhysics.cs` and `sim/Resources/ResourceInventory.cs` (`DrainMix`, `HasDrainablePropellant`,
  `MixBurnTimeAvailable`): find the one "is this group dry" check
- `sim/Resources/EcPoolSnapshot.cs` (alternators: copy their shape), `sim/Resources/ElectricalSystem.cs`
  (`StepPool` b2 and e)
- `sim/Presentation/DemoFreePlaySession.cs` around `EngineThrustFractions` (~6040), the powered step (~4060-4150),
  the EC step call sites (~6158, 6234, 6415)
- `sim/Presentation/DemoFreePlaySession.PartInfo.cs`
- Tests: `PropellantMixTests.cs`, `ElectricalSystem076Tests.cs`, `ActiveEnginesTests.cs`, and the flight-fixture
  notes in `AGENTS.md` "Writing a flight test" (pass `physicsConfig`, real fuel masses)
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`: `EcSunSweep` (~2701), `DescribeEc`, `SetChargeFraction`,
  `PlaceInCircularOrbit`, `MeasureThrust`, `StepSim`

## Block A — mix and EC per kg

- [x] `BuildPropellantMix`: zero-density propellants are left out; fractions renormalised over the rest; the
      all-zero fallback unchanged.
- [x] Helper: EC units per kg of propellant = Σ ratio of `ElectricCharge` entries / Σ(ratio × density) over all
      entries; 0 when no EC or the denominator is 0.
- [x] `SimpleThruster`: optional EC-per-kg (default 0), settable without breaking existing constructors.
- [x] `ActiveEngines`: per group, EC per kg = Σ(ṁᵢ × ecPerKgᵢ) / Σṁᵢ. `TryCreateStockThruster` sets it too.
- [x] Tests: ion mix (Xenon 1.0, no throw), 180 EC/kg, chemical mixes unchanged, group weighting.

## Block B — EC draw

- [x] `EcPoolSnapshot`: electric-engine entries (part id, EC/s at full thrust = full ṁ × ecPerKg, ignoring the
      thrust limiter), built where alternators are built, from the catalogue engine data and the densities the
      session already has. If the snapshot builder has no densities, pass them in.
- [x] `StepPool`: draw += rate × clamp(fraction) for engines in `engineThrustFractions`; zero when
      `drawSuspended`. Included in the draw total the readouts use.
- [x] Tests: 8.74 EC/s at 1.0, 4.37 at 0.5, 0 when absent or suspended.

## Block C — no charge, no thrust

- [x] In the single group-liveness check: a group whose thruster EC per kg > 0 is not live when the vessel's
      pool-only EC total is ≤ epsilon. Both the thrust and `LiveGroups` (the burning set) must use it.
- [x] Session test (ion craft in orbit, attitude dynamics engaged per `AGENTS.md`): 10 s at full throttle gives
      thrust ≈ 2,000 N and xenon ≈ 4.86 units used. Then empty the pool: no thrust, no xenon drawn, engine not
      burning. Refill: burns again. Build the craft from the stock part definitions through `KspCorpus` if
      available (return early when the install is absent, like the other corpus tests), else a hand-built
      equivalent.

## Block D/E — part info and harness

- [x] Part info: engine section shows EC draw at full thrust for EC engines.
- [x] `EcSunSweep`: print the pool before any reset, and mark each reset in the line.
- [x] `IonBurnReport(double seconds)`: see plan §E. Steps synchronously with the existing `StepSim`. Returns text.

## Acceptance (implementer)

- [x] `dotnet test Periapsis.sln` green; report counts.
- [x] `powershell -File unity/sync-plugins.ps1`.
- [x] Unity compile check over MCP (not in play mode; clear console; `AssetDatabase.Refresh(ForceUpdate)` +
      `RequestScriptCompilation`; wait with `timeout 40 tail -f /dev/null`; errors read unfiltered). If the MCP is
      not available, compile offline per `AGENTS.md` "Compile-checking without the Editor" with the csproj in your
      scratch/temp folder, never in the repo.
- [x] Do not enter play mode; the reviewer runs live checks.
