# 308 task - Godot flight gaps: view mode, camera keys, readouts

Read `docs/plans/308-godot-flight-gaps.md`, `AGENTS.md`, `docs/plans/godot/parity-audit.md` (gaps 1, 2 and 5). Branch `308-godot-flight-gaps`.

1. Shared rules. `sim/Presentation/MapCameraRules.cs`: `CameraFocus`, `CycleFocus`, `KeyboardZoomSpeed`, `KeyboardZoomMultiplier`, `FocusClickPixels`, `DoubleClickSeconds`, `DoubleClickPixels`, `FocusCandidate`, `NearestFocusCandidate`. `sim/Presentation/HudText.cs`: `ApoapsisValue`, `PeriapsisValue`, `ApsisLine`, `TwrValue`, `TwrLine`, `AngleValue`, `AttitudeLine`, `TotalDeltaVValue`, `TotalDeltaVLine`. Tests: `tests/Periapsis.Sim.Tests/FlightGaps308Tests.cs`.
2. Unity calls them (C# 9, compiled offline against plugins built from this worktree): `SolarSystemCamera.CycleFocusAll` and the keyboard zoom, `FlightHud` (Ap/Pe, TWR, attitude, total delta-v lines).
3. Godot view mode and camera keys: `FlightInput` (`FlightKeyState` camera keys, `Focus`, `FocusBodyId`, `CameraKeysBlocked`, `TakeZoomDirection`), `Boot.Focus.cs` (focus sync, limits, body target, double click), `OrbitCamera.ZoomBy`, `Boot.Hub.cs` (`_UnhandledInput` passes a left press on), `Map/MapView.CycleFocus` calls the shared cycle, `Ui/UiTheme` click constants point at the shared ones.
4. Godot readouts: `Ui/FlightReadouts` (data panel), `Hud.Place` (heat line under it), `Ui/NavballView` (caption, speed, chip readings), `Ui/StageStackView.CardState.FuelFraction`.
5. Harness: `Hub/CameraInputCheck.Keys.cs` (the `input` scenario's second half), `NavballCheck.cs` (data rows on the pad and in orbit).
6. Backlog: the three stubs `godot-view-mode-cycle`, `godot-flight-camera-keys`, `godot-flight-readouts` and their rows are removed; `godot/README.md` `input` and `navball` rows say what they check now.
7. Run `input`, `navball` (pad and orbit), `map`, `launch`, then `dotnet test Periapsis.sln` once (two `Passed!` lines) with `PERIAPSIS_KSP_INSTALL` set.
