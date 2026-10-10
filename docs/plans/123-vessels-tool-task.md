# 123 task — Vessels tool

Read `docs/plans/123-vessels-tool.md`, `AGENTS.md` (Unity: C# 9, no raw newline in a string literal; UI rules), and
`docs/plans/077-flight-tool-rail.md`.

Read:
- `unity/Assets/Periapsis/Scripts/Tools/CrewTool.cs` and `DockingTool.cs` (whole: how a tool is built, refreshed,
  sized and registered);
- `unity/Assets/Periapsis/Scripts/Ui/UiToolRail.cs`, `Ui/UiKit*.cs` and `Ui/UiTheme*.cs`;
- `FlightHud.cs`, around the `Register` calls;
- `DemoFreePlayHost.HandleCrewInput` / `RetargetCameraOnSwitch` (switch path);
- `sim/Presentation/DemoFreePlaySession.Eva.cs` `SwitchControlTo`, the target setter (grep `TargetVesselIndex`), and
  how `DescribeVessels` in the harness computes distance.

## Block 1 (sim)

1. `VesselList` (plan §1): a record type for one row; the rules shared with `SwitchControlTo` (factor the refusal
   checks into one method both use). Tests per the plan. `dotnet test Periapsis.sln` green; then
   `powershell -File unity/sync-plugins.ps1`.

## Block 2 (unity)

2. `Tools/VesselsTool.cs` (plan §2), with its `.meta` if the project needs one created (follow how the other tools'
   meta files look; Unity creates it on import if absent — say which you did). Register it in `FlightHud`.
3. The host method `SwitchControlFromTool(int index)`, with the same body as the key path (plan §3).
4. Make sure the harness `DescribeDockedTool` / `ClickDockedButton` can see and press the new tool's buttons. Read
   how they find buttons, and name the buttons so a row index addresses them.
5. Offline compile the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`
   with 0 errors.

Do not commit, and do not open the Unity Editor.

## Acceptance

- [x] VesselList + tests; shared refusal rules
- [x] VesselsTool registered; host switch path; harness can drive it; offline compile 0 errors; `dotnet test` green
- [x] Live: list, switch, target, capture (reviewer)
