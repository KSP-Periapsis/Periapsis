# 119 task — canopy heat

Read `docs/plans/119-chute-canopy-heat.md`, `docs/plans/070-reentry-heating.md` (Solution C–E) and `AGENTS.md`.

Read:
- `data/Parts/ParachuteData.cs`;
- `sim/Craft/ParachuteState.cs`;
- `sim/Thermal/PartThermalModel.cs` (recovery temperature, convective coefficient, radiation, substeps);
- `sim/Presentation/DemoFreePlaySession.Thermal.cs`, and how the session advances chute states and where a cut is
  applied (grep `ParachutePhase.Cut`, `ManualCut`);
- the thermal readout and `HeatIndicator`;
- the chute drag area as sampled (grep `DeployCubeOverrides` / chute cube blend).

## Block 1 (sim + data)

1. Data keys and corpus test (plan §1).
2. Canopy temperature model (plan §2), next to the part model, and called from the thermal step. Seed it, step it,
   and cut the canopy at the limit (plan §3), with a message through the existing overheat/message path. Readout
   line (plan §4). Persistence (plan §5): say which option you chose.
3. Sim tests (plan Verification). `dotnet test Periapsis.sln` green; report any moved test and why. Then
   `powershell -File unity/sync-plugins.ps1`.

## Block 2 (harness)

4. In `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`, add `DeployChutesNow()`, which deploys every chute on the
   primary through the session's own action, and add canopy lines to `ReentryRun`/`DescribeThermal`. Keep to C# 9,
   with no raw newline in a string literal. Offline compile the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.

Do not commit, and do not open the Unity Editor.

## Acceptance

- [x] Keys + corpus test; canopy model; cut; readout; persistence; sim tests
- [x] Harness; offline compile 0 errors; `dotnet test` green
- [x] Live envelope (reviewer)
