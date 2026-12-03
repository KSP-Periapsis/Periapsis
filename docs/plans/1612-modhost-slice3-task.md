# 1612 task: modhost native DLL layer, slice 3

Plan: `1612-modhost-slice3.md`. Done by the planning agent itself (owner pre-approved, no stop).

## Steps
- [x] Hook: `IExternalModuleProvider.Step` over all loaded vessels; `ExternalVesselState` with clock, warp, poses, position, bodies, resources;
      `IExternalPart` events/actions/invoke, `SuppliesModule`, `ReplacesPortControls`, resource changes, readouts; `PartActionKind.External`.
- [x] Session: hosts per (vessel, part); loaded vessels within 2.5 km; part-window events and port-duplicate removal; action-group entries and firing;
      idle port behaviour for a supplied module; resource changes applied to the vessel's tanks; `ExternalReadouts`, `ExternalPartCountOf`.
- [x] World and provider: one stand-in vessel per sim vessel, floating origin, bodies with orbits, part poses, part snapshots, flight addons on the
      first step, resource requests from the mirror, `#LOC` resolution.
- [x] Stand-ins: `Orbit`, `CelestialBody.GetWorldSurfacePosition`/altitude from positions, `Planetarium.time`, clock and warp from the sim,
      resources (`Resources.cs`), `ModuleColorChanger`, `UI_*`, `BaseField.uiControlFlight/Editor`, `Part.force_activate` and the active part's
      `OnFixedUpdate`/`OnUpdate`, `Vessel.GetVesselCrew`.
- [x] Second mod: Near Future Electrical `DischargeCapacitor` against the native port.
- [x] Godot: DMagic science script checks the part window (DLL toggle shown, port toggle gone).

## Tests run
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` with `PERIAPSIS_MOD_CORPUS`: 12 passed (5 fast, 7 corpus: 1610's, 1611's two,
  `NativeFlightWorldTests` x3, `NearFutureCapacitorTests`).
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: see the plan's hand-back.
- Godot `-harness science -science-script dmagic`, `PERIAPSIS_MODHOST_NATIVE=1`, modded copy as the install: 8 of 8 checks passed (the new one:
  buttons `[ScienceRun:0, External:1:e:toggleEvent]`), 0 exceptions in the log.
- `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
