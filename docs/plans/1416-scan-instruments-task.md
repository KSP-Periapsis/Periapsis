# Task 1416: scan instruments panel

Done: `sim/Scanning/ScanInstruments.cs`, `sim/Presentation/DemoFreePlaySession.ScanInstruments.cs`, `godot/Scripts/Ui/ScanInstrumentsPanel.cs`, rail tool (`ToolRail.cs`, `ToolIcons.cs`), `Hud.cs` wiring, `tests/Periapsis.Sim.Tests/ScanInstrumentsTests.cs` (8), harness steps 263 to 264 in `MapCheck.ScanMap.cs`.

Run: `-harness map -site orbit` with `PERIAPSIS_MAP_PHASE=scanmap`, `--audio-driver Dummy --max-fps 30`, temp `-saves`.

Update `1400-scansat.md` S7 row when merged.
