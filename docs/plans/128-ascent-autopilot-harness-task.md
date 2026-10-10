# 128 task — ascent autopilot harness

Read `docs/plans/128-ascent-autopilot-harness.md` and `AGENTS.md`.

In `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`, read: `ReentryRun` (its auto-stage and step loop),
`ClimbReport`, `StageSequenceReport`, `PlaceOnReentry` (the attitude maths: aim the control frame as the plan 126
edit does), `SetStabilityAssist`, `TraceOrbit` (apoapsis and periapsis from the physics state), and `RequestStage`.

In the session: `StabilityHoldMode`, `BurningEnginePartIds`, `ThrustForceNewtons`, `SetPrimaryAttitude`,
`ControlFrame`, the throttle setter used by `SetControls`, `LastImpact` / `LastOverheat`, and `ThermalReadouts`.

1. Implement `AscentToOrbitReport` (plan §1–§6), inside the harness. Add thin read-only session accessors only if
   needed, without changing behaviour.
2. C# 9, with no raw newline in a string literal. Offline compile the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.
   If the session changed: `dotnet test Periapsis.sln` green and `powershell -File unity/sync-plugins.ps1`.

Do not commit, and do not open Unity.

## Acceptance

- [x] Harness method; offline compile 0 errors
- [x] Live: Kerbal X and one more rocket (reviewer)
