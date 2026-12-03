# Plan 1791: Firespitter through its own DLL (native host)

**Branch:** `mod-firespitter-native`. **Follows:** plan 1728 (hand-written Firespitter support removed), plan 1634 and 1635 (the native test), plan 1484 (the old port's design, `docs/plans/1484-firespitter-modules.md`).

## 1. Goal

Firespitter runs from its own DLL: the engine (`FSengine`) starts, throttles and spools; the propeller spins; the alternator charges; the wheel rolls and brakes; the texture, mesh and fuel switches change in the editor. Fixed generically, no mod names in core.

## 2. Finding

The staging pass (`DemoFreePlaySession.StepFrame`, the stage press) lit only parts the sim takes as engines (a stock `ModuleEngines` or a demo engine on the part, `IsEnginePart`), chutes and fairings. Plan 1728 removed the port that gave `FSengine` its stock equivalent, so the biplane engine was never lit: `ActivatedPartIds` stayed empty, the provider never got `OnActive`, and `FSengine` stayed `EngineIgnited False`.

## 3. Change

- `sim/Presentation/DemoFreePlaySession.cs`: a part with a MODULE the provider runs from its own code (`ExternalModules.Provider.SuppliesModule`, read from the definition's node names by the new `RunsSuppliedModule`) is lit by its stage, as a stock staging does for every module. Generic: no mod name in core.
- `modhost/Tests/FirespitterFromDllTests.cs`: the flight vessel is the stand-in in `FlightGlobals.Vessels`; `provider.World.Vessel` is the editor's and does not carry the part. The test asserts the engine ignites, spools past 150 RPM and gives over 20 kN at full throttle, and prints every module's numbers.
- `sim/Docs/ModCompatibilityNotes.cs`: the Firespitter row is rewritten from the measurement. `docs/43-mod-compatibility.md` regenerated from the modded copy (`tools/modding-doc.ps1 -Mods <copy> -Write`); the Sim doc tests pass against the copy.

## 4. Measurement (biplane craft, `tools/bench/firespitter-biplane.craft`, modded copy with Firespitter)

After 5 s at full throttle, from the DLL's own state:

| Module | Result |
|---|---|
| `FSengine` | lit by the stage; `EngineIgnited True`, `RPM 200.8 of 600` (40 a second, as `powerProduction`), `finalThrust 25`, `requestedThrottle 1` |
| `FSengineSounds` | runs, no exception |
| `FSplanePropellerSpinner` | runs, but `currentRPM 0`, `targetRPM 0`: **does not spin** |
| `FSalternator` | runs; `chargeRate 0.01`; charge not measured |
| `FSwheel`, `FStextureSwitch2`, `FSmeshSwitch`, `FSfuelSwitch` | not on the test craft, not measured |

Exceptions in the mod's code: 0.

## 5. Not done (gaps)

- **The craft is not pushed by the engine's thrust.** The sim has no engine spec for `FS_BiplaneEngine` (it is not a stock engine to the sim), so the thrust exists only in `FSengine`'s own state. Fixing it needs the sim to take the DLL engine's thrust and propellant, a bigger change than this plan.
- **Propeller does not spin.** The head's spin spec for Firespitter propellers was in the removed port. Not found in this session.
- **Alternator, wheel, texture, mesh and fuel switch** are not verified.
- **Editor screenshot not taken.** The flight shot is the pad view of the biplane on the pad (`C:\tmp\fs1-shots\harness-pad-idle.png`); the craft is small and the engine is not burning there.

## 6. Verification

- Firespitter native test: passes (1 test).
- `ModCompatibilityDocTests` and `ModdingSurfaceDocTests` against the modded copy: 9 passed.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,318 passed; Sim 6,187 passed, 1 skipped; ModHost native 106 passed. No warnings in the solution build output; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.

## 7. Outcome

The engine now lights from its stage through its own DLL and spools and gives its thrust there (25 kN at full throttle, 200 RPM after 5 s). The sim does not carry that thrust, the propeller does not spin, and the alternator, wheel and switches are unmeasured. The Firespitter row is updated to say so.
