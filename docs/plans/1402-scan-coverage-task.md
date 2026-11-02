# Task 1402: scan coverage model and the SCANsat parts

Done:
1. Branch `1402-scan-coverage` from `origin/main`.
2. Resolved the 1400 SRC items from the mod's published source (`1402-scan-coverage.md` section 1).
3. `data/Parts/Modules/ScannerModules.cs`, `ScanSatModules.cs`; registered `SCANsat` and `SCANexperiment` in `ModuleBehaviourRegistry.BuiltIn`; `IModuleStepContext.Scan`.
4. `sim/Scanning/` (coverage, store, pass) and `DemoFreePlaySession.Scan.cs`; hooks in `DemoFreePlaySession.cs` (step, save), `.Abundance.cs` (scenario load), `.Modules.cs` (readout, collect).
5. Tests: `tests/Periapsis.Sim.Tests/ScanCoverageTests.cs` (quick tier: pure coverage maths; `ScanCoverageFlightTests`, slow tier: flown synthetic scanner), `ScanSatModdedTests.cs` (install tier, the modded copy).
6. Quick tier green (Data 1130, Sim 5270), `godot/` and `sim/` build with 0 warnings.

Left to later plans: S2 hook (reads `ScanPercent`), S4 map window, S5 overlay, S6 anomalies, deploy-animation gate, per-body background setting.
