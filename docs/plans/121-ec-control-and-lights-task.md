# 121 task — EC control rule, lights, tracking angle

Read `docs/plans/121-ec-control-and-lights.md`, `docs/plans/076-*.md` (Solution and Outcome; glob for the name) and
`AGENTS.md`.

Read:
- `data/Parts/CommandModuleData.cs` and `data/Parts/EcConsumerData.cs`;
- the session's EC step (grep `ElectricCharge` and `_ecConsumersByPartName` in `sim/Presentation`);
- where the step's controls are built and applied (grep `FlightControls`, `PitchRate`, `RequestStage` /
  `TryStage`);
- how chute state is stored per part on `WorldVessel`, partitioned on split, and saved in `FlightSave`;
- `PanelTrackingState`;
- the part-window action list (grep `ActionParachuteDeploy` for the pattern);
- the HUD messages (`FlightMessage` / `LastOverheat` pattern).

## Block 1 — control rule (sim)

1. `HasControlAuthority` and its application (plan, Solution "Control"), with a HUD-visible reason. Tests as in the
   plan.

## Block 2 — lights (sim + data)

2. Light state, draw, empty-pool switch-off, part action, split and save (plan, Solution "Lights"). Tests.

## Block 3 — tracking angle

3. Wrap and save/load (plan, Solution "Tracking angle"). Tests.

## Then

4. `dotnet test Periapsis.sln` green; report moved tests and why. Run `powershell -File unity/sync-plugins.ps1`.
5. Unity, only if needed for the live check: a harness method `DrainCharge(double units)` that takes EC from the
   primary, and `SetLights(bool)`. Also any presenter wiring for the part-window action label, if the window builds
   its labels in `unity/`. Keep to C# 9, with no raw newline in a string literal. Offline compile the scratch project
   at
   `<scratchpad>\unitycheck\unitycheck.csproj`.

Do not commit, and do not open the Unity Editor.

## Acceptance

- [x] Control rule + tests
- [x] Lights + tests
- [x] Tracking angle + tests
- [x] `dotnet test` green; plugins synced; offline compile 0 errors
- [x] Live: drained probe, recharge, light draw (reviewer)
