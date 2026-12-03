# 1680 task: modhost breadth 3

Plan: `1680-modhost-breadth-3.md`. Branch `1680-modhost-breadth-3` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] The fly-by-wire pass: `IExternalModuleProvider.AutopilotCommand`, `ExternalAutopilotCommand`, `ExternalVesselState.PlayerControls`/`AngularVelocity`/
  `MomentOfInertia`; `NativeModuleProvider.Autopilot.cs` (runs `OnAutopilotUpdate`, `OnFlyByWire` on the pilot's controls); the session's
  `DemoFreePlaySession.ExternalAutopilot.cs` (applied before control authority; the next pass starts from the pilot's controls, also on a second tick in a frame).
- [x] What the autopilot's attitude controller reads: `vessel.MOI`, `obt_velocity`/`obt_speed`, `north`/`east`, every part's `rb.angularVelocity`;
  `ModuleReactionWheel` as a companion stand-in.
- [x] Signs measured with the attitude hold (four pitch/yaw choices, then the rate's sign).
- [x] `Vector3d.ToString` (components).
- [x] `ModAutopilotTests` (fixture mod's `TestAutopilotAddon`): the command from the pilot's controls; our convention and back.
- [x] Harness `-mods-autopilot` after `-mods-flight-computers`: launch, attitude window, orbit normal, error sampled 20 s; first-run notice closed at the
  flight's start; the orbit readout's lost first click retried and reported.
- [x] Census before/after; per-mod status.

## Runs
- Census (whole corpus, 63 DLLs): before and after the same: types 7,695/7,900, methods 66,054/67,964, stand-in references 24,273/27,911, distinct missing
  3,399 (this plan wired existing members; `Vector3d.ToString` is an override, not a reference). No DLL a player sees running misses members: the planet
  pack (`Kopernicus*`), the visual mod's 9 DLLs and the texture loader are read natively, not run; the community fixes' gaps are Harmony patch targets;
  `SCANmechjeb` 39/40 (`MechJebCore.target` absent from the installed autopilot: a version mismatch between those two mods); `CC_RemoteTech` 24/28 and
  `KerKonConConExt` 136/149 (their other mod is not in the corpus); `KSPSteamCtrlr` 1/22 (controller input); `FerramAerospaceResearch.Base` 638/640.
- Per mod (what the player sees): autopilot (MechJeb2) partly: windows, readouts, attitude hold flies the craft (slowly), ascent/landing not measured;
  flight engineer works; alarm clock works; SCANsat partly (drop-downs unchecked); DMagic, Near Future, Dynamic Battery Storage, SystemHeat, Firespitter,
  B9PartSwitch, B9 Animation, Kerbal Actuators, SmokeScreen, Contract Configurator, RasterPropMonitor, CustomBarnKit, ModuleManager, ReStock as their plans
  measured (bind and compile whole here); aerodynamics mod partly (plans 1665, 1673, 1681); community fixes partly; planet pack and visual mod natively.
- `ModAutopilotTests` 2/2. Quick tier (install set): Data **1,349/1,349**, ModHost **38/38**, Sim **6,130/6,131** (1 skipped) (before the rebase onto plan 1681).
- Whole ModHost project with `PERIAPSIS_MOD_CORPUS`: **120/121** (29 min); the failure, `FlightHookTests.Recon_scope_from_its_dll_keeps_its_own_situation_rule`
  (expects 30, both port and DLL give 60), fails the same on the base branch without this change.
- Harness `editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot 1` (corpus copy, `--max-fps 30`, `--audio-driver Dummy`, temp saves and
  settings, `PERIAPSIS_QUALITY=0`): final runs passed, exit 0: error 88.6 -> 47.5 and 88.3 -> 48.4 degrees in 20 s, 0 mod exceptions.
- `--no-incremental`: `Periapsis.sln`, Godot, ModHost tests: 0 warnings.
- Rebase onto plan 1681 (it writes the surface command into `ctrlState`): the autopilot's pass now uses its own state and writes `ctrlState` only when it steers.
