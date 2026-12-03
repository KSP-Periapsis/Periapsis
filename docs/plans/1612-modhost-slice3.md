# 1612: modhost native DLL layer, slice 3 (the world mirror, addons, events, other vessels, a second mod)

**Status:** done on the experimental branch `experimental-native-modssupport` (owner pre-approved 2026-11-11: "just continue implementing"; never merged to `main`).
**Branch:** `1612-modhost-slice3`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1612-modhost-slice3-task.md`. **Builds on:** plans 1610, 1611 (its "Next slice" list).

## Goal
1. Mirror the sim into the stand-in world: each part's pose, the vessel's latitude, longitude and altitude, the sim's clock (`Planetarium`) and warp rate,
   `Planetarium.Sun` and every body's orbit, enough for DMagic's flight code.
2. Start DMagic's flight-scene addons with what they need (`TimeWarp`, the parts' saved snapshots), 0 exceptions.
3. Route a DLL module's other events and actions (DMagic's "Toggle Magnetometer") into the part window and action groups, and hide the native port's
   duplicate controls on a part the DLL supplies.
4. Run DLL modules on loaded vessels the player does not control, with save and load.
5. A second mod: one part module of another popular DLL mod through the layer, compared with our native port.

Not in scope: changing any native port's behaviour (the recon scope's `totalScienceLevel` gap is handled on `main` separately).

## Provenance (unchanged from 1610/1611)
Mod DLL metadata (`docs/analysis-tools/modsigs` on `DMagic.dll` and `NearFutureElectrical.dll`), the archived modder API reference for behaviour
labelled `[P]`, our own sim. No original or engine-vendor assembly was opened, loaded or reflected over; nothing under `../unity-merged`,
`../decompiled` or `RECONSTRUCTION-NOTES.md` was read. Every new stand-in name is one a mod DLL references.

## Design
- **Hook (sim, engine-neutral).** `IExternalModuleProvider.Step(seconds, vessels)` replaces the per-part `Tick`: the session mirrors every loaded vessel
  that has external parts (the controlled one first) and the provider ticks its world once. `ExternalVesselState` gains the vessel key and name, `Active`,
  `UniversalTime`, `WarpRate`, the body-relative position, the parts' poses (vessel frame), the bodies (`ExternalBody`: size, gravity, spin,
  atmosphere, orbit elements in degrees, position), the external parts' own resources and the vessel's resource totals; latitude and longitude are now
  measured (`BodyFixedFrame.ToSpherical`). `IExternalPart` gains `Events`/`Actions`/`Invoke` (`ExternalControl`), `ReplacesPortControls`,
  `SuppliesModule`, `TakeResourceChanges` (`ExternalResourceChange`) and `Readouts`. `PartActionKind.External` is the action-group kind of a DLL action.
- **Session (`DemoFreePlaySession.ExternalModules.cs`).** Hosts are keyed by vessel and part. Loaded vessels: the controlled one plus every craft within
  `ExternalModules.LoadRangeMetres` (2.5 km, the original's default load range `[P]`); a vessel leaving the range unloads (its saved state stays in
  `ExternalModuleStates`). The part window gets the DLL's events (`External:<id>`; the experiment's own run/reset/review stay the session's), and loses
  the port's deploy toggle (when a DLL module plays the deploy clip) and the port's `Module:<name>:...` actions of a module the DLL supplies.
  `ActionGroupEntries` adds the DLL's actions (default group, or the craft's assignment keyed `(module, ordinal, action)` as the original keys them) and
  drops the port's catalogued deploy toggle / module actions it replaces; `TriggerActionGroup` fires them with the group's new state. A port behaviour
  whose module the DLL supplies on that part stays idle (`StepModuleBehaviours`). A DLL's resource moves are applied to the vessel's tanks after the step.
- **Provider and world (`modhost/Runtime`).** One stand-in vessel per sim vessel (`NativeWorld.VesselFor`), floating origin at the active vessel, bodies
  mirrored with orbits and parents (`MirrorBodies`; the root is `Planetarium.Sun`), the sim's axes swapped into the stand-in's Y-up frame `[H]`, parts
  parented to their vessel and posed each step, each part's `ProtoPartSnapshot` (in the vessel's `protoVessel`) refreshed from the modules' saves.
  Flight-scene addons start on the first step (vessels and parts in place). Resource requests are answered from the step's mirror
  (`GameHooks.RequestPartResource`): a resource the part holds moves in the part, anything else in the vessel pool, clamped `[H]`.
- **Stand-ins.** `Orbit` (fields DMagic reads, `getPositionAtUT` by Kepler's equation), `CelestialBody.GetWorldSurfacePosition`, altitude from
  positions, `Planetarium.GetUniversalTime`/`time` and `TimeWarp.CurrentRate` from the sim; `Part.Resources`, `RequestResource` (three overloads),
  `GetConnectedResourceTotals`, `AddThermalFlux`, `force_activate`, `findFxGroup`, `Vessel.GetVesselCrew`, `ResourceFlowMode`, `PartResource*`,
  `ModuleColorChanger`, `UI_Control`/`UI_FloatRange`/`UI_Toggle`/`UI_Scene`, `BaseField.uiControlFlight/Editor`. An active part calls its modules'
  `OnFixedUpdate`/`OnUpdate` each tick (`[P]`, archived reference). `#LOC` keys resolve through the install's dictionaries.

## Acceptance
- `modhost/Tests/NativeFlightWorldTests` (corpus): mirror, addons, part window and action groups, a second vessel saved and unloaded.
- `modhost/Tests/NearFutureCapacitorTests` (corpus): Near Future Electrical's `DischargeCapacitor` from its DLL against the native port.
- `-harness science -science-script dmagic` with `PERIAPSIS_MODHOST_NATIVE=1`: every check, including the new part-window check.
- Quick tier unchanged; `Periapsis.sln` and `godot/` 0 warnings.

## Outcome (2026-11-11)
- **Mirror:** in a pad flight the stand-in's `Planetarium.GetUniversalTime()` equals the sim's UT (11674.507 s both), the vessel is at latitude
  -0.09691 (the stock pad -0.096910) and longitude -74.558, altitude 70.1 m; `TimeWarp.CurrentRate` follows the step's warp (1, then 4). The star is
  `Planetarium.Sun`, the home body orbits it (`orbit.referenceBody`, `orbitingBodies`), and its `orbit.getPositionAtUT(UT)` lands **18 m** from the
  mirrored position on a 13.6e9 m orbit (period 9,203,545 s), so the elements and the axis mapping agree. Altitude from positions agrees with the
  mirrored altitude within 50 m. The boom part sits 0.840 m from its vessel's origin in both frames.
- **Addons:** DMagic's `DMSeismicHandler` (its one Flight addon) starts and runs; **0 exceptions** in every corpus test.
- **Events/actions:** the boom's part window with the layer: `ScienceRun:0` ("Log Magnetometer Data") and the DLL's own `toggleEvent`
  ("Toggle Magnetometer"); the port's "Deploy Magnetometer" toggle is gone (with the layer off it is there). Pressing the DLL's button deploys the
  module (`IsDeployed` False -> True); assigning the DLL's toggle action to Custom 1 and firing the group runs it (1 action ran, `IsDeployed` -> False),
  and the port's catalogued deploy toggle is not in the group. Godot harness: the window shows `[ScienceRun:0, External:1:e:toggleEvent]`.
- **Other vessels:** a copy of the craft 100 m away, not controlled, gets its own stand-in vessel (2 in the world) and its DLL module; the result it
  holds in its saved node (`magScan@KerbinSrfLandedLaunchPad`) is copied into that vessel's science state; its MODULE node survives
  `ToFlightSaveText` -> `FromFlightSave`; moved to 10 km it unloads (0 DLL parts, 1 stand-in vessel) and its saved node stays.
- **Second mod: Near Future Electrical `DischargeCapacitor`** (`capacitor-0625`, from `NearFutureElectrical.dll`; 7 part module classes load, 8
  types fail on UI/IMGUI and converter stand-ins not built). Same craft and start (store 800, vessel charge 40), against
  `mods/NearFuture/Sim/DischargeCapacitorBehaviour.cs`: **charging 2 s: port 816.000 stored / 24.000 EC, DLL 816.000 / 24.000; discharging 0.1 s:
  port 800.000 / 40.000, DLL 800.000 / 40.000.** The part window shows the DLL's "Enable Recharge", "Discharge Capacitor" and "Toggle Capacitor
  Panel" (labels from the mod's own localisation) instead of the port's seven `Module:DischargeCapacitor:*` buttons; readouts "Status: Ready",
  "Discharging 160,00 EC/s", "Discharge Rate: 160". 0 exceptions.

## Guesses (`[H]`) left in
The stand-in frame is the sim's with axes 2 and 3 swapped and a rotation's handedness reversed; longitude 0 of `GetWorldSurfacePosition` lies on +X
(the body's spin is not held); `GetLatitude/GetLongitude` and the biome map answer with the nearest loaded vessel's values; a non-controlled vessel is
never "splashed"; a resource request ignores the flow mode (own part first, else the pool, clamped, the pool spread over tanks in order); a DLL module
with an `animationName` field replaces the port's deploy toggle; science-role member names are the stock experiment's; `ResourceFlowMode` and
`UI_Scene` numbers.

## Next slice (suggestion)
Show the DLL readouts in the Godot part window (the session exposes `ExternalReadouts`; the head does not draw them yet) and the capacitor's slider
(`UI_FloatRange`); the editor's action-group assignment for DLL actions (flight only now); a part's heat from `AddThermalFlux` into our thermal model;
the remaining Near Future Electrical types (converters, reactors: `BaseConverter`, `ModuleResourceConverter`, `FloatCurve`, `ModuleCoreHeat`) and the
IMGUI/launcher stand-ins for mod windows; a vessel switch keeping each stand-in vessel's state; vessels beyond the load range as unloaded
`ProtoVessel`s for addons that read them (DMagic's seismic pairing across vessels).
