# 118 task — heat shields burn ablator

Read `docs/plans/118-heat-shield-ablation.md`, `docs/plans/070-reentry-heating.md` (Solution C–E and Outcome), and
`AGENTS.md`.

Read:
- `sim/Thermal/PartThermalModel.cs` (whole) and how the session calls it (grep `PartThermalModel` in
  `sim/Presentation`): the per-part temperatures, the conduction pairs, the substepping, overheat.
- How a part's resources are stored and drained in the vessel inventory (grep a resource drain such as the engines'
  `LiquidFuel` use or the EC consumers).
- The thermal readout (`ThermalReadouts`).
- The data readers next to `ParachuteData` / `SolarPanelData` for the pattern of a module parser and its by-name
  map.

## Block 1 — data and model (sim + data)

1. `data/Parts/AblatorData.cs` (`ModuleAblator`, plan §1), by-name map like its neighbours, and a corpus test
   (guarded like the other corpus tests): 8 entries with the census values. Plumb the map into the session the way
   the other module maps go.
2. In the thermal model (plan §2–§4):
   - per shield: rate, mass loss, heat removed;
   - conduction scaled by `reentryConductivity` while ablator > 0;
   - integrated inside the existing substep loop. Keep the existing thermal behaviour bit-identical for parts with
     no ablator (existing tests must not move).

   Expose the per-step ablator loss per part so the session can drain it.
3. Session: drain the loss from the vessel inventory for that part (plan §5); the readout shows ablator left (§6).
4. Tests per the plan's Verification (sim); `dotnet test Periapsis.sln` green (report any moved test and why);
   `powershell -File unity/sync-plugins.ps1`.
5. If the harness's `ThermalReport` / `ReentryRun` output needs the ablator figures, add them to
   `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`. Keep to C# 9, no raw newline in a string literal. Offline
   compile with the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.

Do not commit, and do not open the Unity Editor.

## Acceptance

- [x] AblatorData + corpus test
- [x] Ablation in the thermal model; drain; readout; sim tests; existing thermal tests unchanged
- [x] `dotnet test` green; plugins synced; offline compile 0 errors
- [x] Live re-entry cases (reviewer)
