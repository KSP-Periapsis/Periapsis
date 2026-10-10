# 137 task — deorbit-and-land harness

Read `docs/plans/137-deorbit-and-land-harness.md`, and in `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`:
`AscentToOrbitReport` and its helpers (`AscentOrbit`, `SetAscentControls`, `AscentStageAvailable`, `AscentCanLift`),
`ReentryRun`, `StageSequenceReport`, `DescribeThermal`, `StepWarp`. In the session: `StabilityHoldMode`,
`PrimaryCrew`, the stage stack in `BuildFlightHudSnapshot`, `ChutesWaitingForSafeOpen`, `IsLanded` / `IsCrashed`,
`LastImpact`.

1. Implement `DeorbitAndLandReport` (plan §1–§4) inside the harness only. If you add thin read-only session accessors,
   they must not change behaviour.
2. C# 9, with no raw newline in a string literal. Offline compile the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.
   If sim changed: `dotnet test Periapsis.sln` and `powershell -File unity/sync-plugins.ps1`.

Do not commit, and do not open Unity.

## Acceptance

- [x] Harness method; offline compile 0 errors
- [x] Live: Kerbal X (reviewer): found the plan 138 defect; the full return is in 138
