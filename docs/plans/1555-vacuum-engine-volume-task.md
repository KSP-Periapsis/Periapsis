# Task 1555: vacuum engine volume

Implemented with its plan (owner pre-approved, no approval stop).

1. `data/Settings/SoundSettings.cs`, `GameSettingsStore.cs`: `VacuumEngineGain` (default 1, clamped 0..1, written when not default).
2. `sim/Presentation/SoundRules.cs`: `VacuumGain` = 1; `AirGain(pressure, vacuumGain)`. `FlightSoundDirector.cs`: use `Mix.VacuumEngineGain`.
3. `godot/Scripts/Settings/SettingsService.cs`: `SetSound` keeps the value. `FlightSound.PressureOverrideAtm`, `SoundCheck`: vacuum read from 60 s, formula uses the setting.
4. Tests: `SoundRulesTests`, `AudioTests`.

Done when: quick tier + `SoundRulesTests` + `AudioTests` pass, `-harness sound` passes with before/after vacuum numbers, `dotnet build` of the solution and `godot/` has 0 warnings.
