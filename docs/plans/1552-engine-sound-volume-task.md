# Task 1552: engines make the sound their EFFECTS ask for

Implemented together with its plan (owner pre-approved, no approval stop).

1. `data/Parts/PartSoundData.cs`: conventional group names for an engine part's unbound roles; tangents in `SoundCurvePoint`; `SoundVoice.Mode`; `PartSoundSpec.OfMode`.
2. `sim/Presentation/SoundRules.cs`: Hermite in `CurveValue`. `FlightSoundDirector.cs`: `EngineSoundInput.Secondary`, mode filter for loops and shots.
3. `godot/Scripts/Audio/FlightSound.cs`: pass `EngineSecondaryMode`. `godot/Scripts/Harness/Audio/SoundCheck.cs`: tangents and modes in the independent check.
4. `tests/Periapsis.Sim.Tests/EngineSoundCensusTests.cs`.
5. `docs/29-part-effects.md` section 8 question 2: note the engine default.

Done when: quick tier + `EngineSoundCensusTests` + `SoundRulesTests` pass, `-harness sound` passes on the stock and the modded Kerbal X, `dotnet build` of the solution and `godot/` has 0 warnings.
