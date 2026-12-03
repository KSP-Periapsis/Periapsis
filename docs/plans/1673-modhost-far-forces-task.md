# 1673 task: the aerodynamics mod's body forces, editor analysis and an opt-in aero hook

Plan: `1673-modhost-far-forces.md`. Branch `1673-far-forces` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] Stand-in `FlightIntegrator.FixedUpdate`/`UpdateAerodynamics` (`modhost/Stubs/Assembly-CSharp/FlightIntegrator.cs`): per-part airflow,
  dynamic pressure, `dragScalar`, `bodyLiftScalar` through the virtual the flight-integrator mod overrides.
- [x] `EngineersReport.UpdateDesignConcern` (`modhost/Stubs/Assembly-CSharp/GameUi.cs`).
- [x] Core hook: `ExternalModules.ReplaceAerodynamics`, `IExternalModuleProvider.TakeAeroForces`, `ExternalAeroForces` (`sim/World/ExternalModules.cs`);
  `VesselDragOcclusion.ExternalAero`, `ExternalAeroLoad`, `VesselAeroSampler.External` (`sim/Aero`); the session's
  `_externalAero`, `ExternalAeroLoadAbout`, `LastExternalAero`, `ExternalAeroApplied`.
- [x] Provider: `CollectAeroForces`, `TakeAeroForces` (kN to N), `PERIAPSIS_MODHOST_NATIVE_AERO=1` in `InstallIfEnabled`.
- [x] Tests (`FerramAerospaceFromDllTests`): the AoA 0/5/10 comparison with the plan 355 cross-check; the editor analysis over an editor craft;
  the plane flown on the mod's forces.
- [x] Harness `editor-part-mods -mods-aero-fly` (`EditorCheck.AeroWindows.cs`).
- [x] Census before/after.

## Runs
- Quick tier (install set, corpus unset): ModHost **36/36**, Data **1,332/1,332**, Sim **6,081/6,082** (1 skipped); after the rebase onto the branch
  (which had merged `main`): ModHost **36/36**, Data **1,349/1,349**, Sim **6,130/6,131** (1 skipped), and the three new FAR tests alone again 3/3.
- Each new or changed FAR test alone with `PERIAPSIS_MOD_CORPUS` (they return early when another test's mod context is in the process): the AoA comparison,
  the editor analysis (and its negative control), the hook flight: passed.
- Whole ModHost project with the corpus (`--blame-hang-timeout 8m`): **121/121** in 49 min (CorpusGuard included); the FAR tests return early there
  (other mod contexts in the process) and were run alone after the last change: 4/4 (comparison, hook flight, editor analysis, windows).
- Harness on a fresh corpus copy without `CKAN` (`C:/tmp/mc1673`), temp saves and settings, `--max-fps 30`, `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`:
  `-mods-aero-windows` passed (0 null references, `flightDataRows` 34); `-mods-aero-fly` with `PERIAPSIS_MODHOST_NATIVE_AERO=1` passed (237/237).
- `--no-incremental`: `Periapsis.sln`, Godot head, ModHost tests: 0 warnings each.
- Census before (base commit worktree) and after: identical (see the plan).
- Not run: the full solution suite (the orchestrator's).
