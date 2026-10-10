# 122 task — switch to distant vessels

Read `docs/plans/122-switch-to-distant-vessels.md`, `docs/plans/071-crew-and-eva.md` (the control-switching section, §13) and
`AGENTS.md`.

Read:
- `sim/Presentation/DemoFreePlaySession.Eva.cs` (`SwitchControlTo`, `RemapVesselIndices`, `ApplyLoadedVesselState`
  callers);
- in `DemoFreePlaySession.cs`: `ApplyLoadedVesselState`, `TryPositionPhysics`, `MaintainNearbyPhysics` (pack/unpack),
  and every use of `PadBodyId`, `FindBody(World, PadBodyId)` and the elevation sampler, to find what is tied to the
  launch body;
- the tests that cover switching (grep `SwitchControlTo` in tests).
- In unity: `DemoFreePlayHost.HandleCrewInput` / `RetargetCameraOnSwitch`, and how the host picks the body for
  terrain and camera (grep `PadBodyId` in `unity/Assets/Periapsis/Scripts`).

## Block 1 (sim)

1. Plan §1–§3.
2. Tests per the plan's Verification. For "another body", build the second vessel around the moon-equivalent body
   used in existing tests (grep for a non-home body id in tests).
3. `dotnet test Periapsis.sln` green; report moved tests and why. Run `powershell -File unity/sync-plugins.ps1`.

## Block 2 (unity, only what is needed)

4. Plan §4.
5. A harness method `SpawnVesselInOrbit(string stockCraftName, int bodyId, double altitudeMetres, double
   meanAnomalyDegrees)`. It adds a second vessel (not replacing the primary), so the live check can switch to it.
   Use the session's own spawn helpers (`CraftSpawn.ToCircularOrbit` and `World.AddVessel`, as the docking pair does);
   add a session method if needed.
6. Offline compile the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.
   Keep to C# 9, with no raw newline in a string literal.

Do not commit, and do not open the Unity Editor.

## Acceptance

- [x] Range limit removed; outgoing to rails beyond pack range; incoming body follows; tests
- [x] Unity body/camera follow; harness spawn; offline compile 0 errors; `dotnet test` green
- [x] Live: switch across the planet and to another body (reviewer)
