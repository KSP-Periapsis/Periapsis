# 1932: the external-module tick with 55 mods costs 14 ms a frame, not 78 to 107 ms

Branch `1932-external-module-tick-cost`, from `origin/experimental-native-modssupport` at `0fe32cb7` (plan 1930's overlay fix and plans 1931 and 1933 are in it; the
first measurements were on `0844f59a`, before the rebase, and are kept below as the attribution).

## Goal

Plan 1927 measured the native mod host at 78 ms a frame on the pad and 107 ms in a launch with the 55-entry list of plan 1891, and 70 ms of the external-module
tick sat in no lap. Step 1 names that time. Step 2 removes the biggest items without changing what the mods see. Target: full-mods `pad-idle` and `launch`
mean frame under 30 ms (or as low as reachable, with the remainder named), mod exception digest unchanged, MechJeb ascent still with 0 mod exceptions and in orbit.

## Result

| Scenario (55 mods, `PERIAPSIS_MODHOST_NATIVE=1`, uncapped, vsync off) | Base `0fe32cb7` | Branch | Ratio |
|---|---|---|---|
| `pad-idle`, mean frame after warm-up, 2 runs | 126.38, 119.09 (mean **122.7** ms) | 13.68, 14.53 (mean **14.1** ms) | 8.7 x |
| `launch`, mean frame after warm-up, 2 runs | 124.58, 119.74 (mean **122.2** ms) | 14.16, 14.51 (mean **14.3** ms) | 8.5 x |
| `pad-idle`, frames over 50 ms after warm-up | 150 of 150 (both runs) | 0 of 150 (both runs) | |
| `launch`, frames over 50 ms after warm-up | 750 of 750 (both runs) | 0 of 750 (both runs) | |
| `pad-idle`, mod exceptions (`modExceptions.total`) | 50 | 50 | unchanged |
| `launch`, mod exceptions | 51 | 51 | unchanged, **not 0** (see below) |
| Altitude at the end (`pad-idle` / `launch`) | 13.7071 m / 3,879.697 m | 13.7071 m / 3,879.697 m | identical |

Denominators: `pad-idle` is 300 frames (150 after the 150-frame warm-up); `launch` is 900 frames (750 after warm-up). Two runs per cell, one process each, run
alternately, one at a time; the machine was shared with other agents (the same base build measured 78 ms in plan 1927 and 120 to 134 ms here), so compare ratios.

The 14 ms is with the mods running. The same branch with no mods (one `pad-idle` run, on `0844f59a`, before the rebase) takes 6.46 ms (plan 1927 measured
7.11 ms without mods), so the mods still cost about 7.6 ms a frame on the pad.

**Mod exception digest.** The launch's 51 exceptions are the same on base and branch, and are not in this plan's scope: FerramAerospaceResearch `FixedUpdate`,
`OnGUI`, `LoadSettings` and `CalculateVesselAeroProperties` exceptions (36 in the digest), DynamicBatteryStorage `SupportedModules` and `HandlerCategories` NullReference (12),
KSP-Recall `Globals` constructor (2), Kopernicus `Injector.Awake` (1). The brief asked for launch digest 0; that is not reached, and it is not caused by this change. The pad's 50 are the same set.

**MechJeb ascent** (`editor-part-mods -mods-flight-computers -mods-autopilot ascent`, `-ascent-until 12400`, the plan 1917 command): on the rebased branch
`passed: true`, `modExceptions: 0`, `exceptionGroups: []`, apoapsis 80,127.5 m, periapsis 79,509.2 m (a closed orbit). On `0844f59a` the same check failed on one
exception, the ModuleManager `FileNotFoundException` for the overlay's `Assembly-CSharp.dll` (plan 1930's regression, fixed on origin by `307d660c`).

## Step 1: the laps (`PERIAPSIS_MOD_LAPS=1`, with the frame profiler)

The external-module step had no laps for its own phases. Added (in `DemoFreePlaySession.ExternalModules.cs`, and in `NativeModuleProvider.GuiPass`, `EngineRuntime.SendToAll`
and `CanvasUiRecorder.Record`): `ext.*` laps around each phase of `TickExternalModules` (supply once, unloaded mirror, host creation, bodies, the views, `LoadVesselState`,
`provider.Step`, `TakeAeroForces`, autopilot, hidden objects, and per host: resources, heat, science, `SaveState`), `ext.view.*` inside `ExternalVesselView`, and
`np.gui.*`, `gui.send.*` and `canvas.*` for the GUI pass. A lap is a no-op while the profiler is off.

Attribution on `0844f59a` with the laps on, `pad-idle`, mean ms a frame after warm-up (the frame was 128 ms with the laps on):

| Lap | Before the fixes | After fix 1 (working folder) | After fix 2 (window memo) |
|---|---|---|---|
| frame (laps on) | 128.1 | 53.9 | 20.5 |
| `tick.science` (the external step) | 122.5 | 42 to 53 | 11.7 |
| `ext.host.save-state` (73 hosts) | 23.7 | 0.2 | |
| `ext.host.heat` (73 hosts) | 23.0 | 0.2 | |
| `ext.host.resources` (73 hosts) | 22.8 | 0.05 | |
| `ext.provider-step` | 51.7 | | 9.5 |
| `np.gui` (the GUI pass) | 45.3 | 42 to 56 | 2.6 |
| `canvas.record-total` (the canvas windows) | | | 1.7 |
| `canvas.root DialogCanvas` (2 children) | | 41.9 | 0.2 |
| `np.world-tick` | 3.9 to 10.8 (run to run) | | 5.7 |

The two big items were measured as follows. A lap on one call at a time showed about 0.3 ms for each of the three host calls that open a folder scope
(`TakeResourceChanges`, `TakeHeatKw`, `SaveState`), and about 0.001 ms for the calls that do not (`SyncExternalScience`). That is the `InstallFolderScope`, which changes
the working folder to the install and back on every provider call. Inside the GUI pass, `SendToAll` itself took 0.6 ms (the `OnGUI` callbacks 0.02 ms); the 42 to 56 ms was
`GuiRecorder.EndPass`, which runs the canvas contributor, whose windows for one dialog canvas took 42 ms: the word wrap of a mod's text measured every prefix of every
line through the head's font, every GUI pass.

## Step 2: the fixes (what the mods see is unchanged)

1. **One working-folder change per step, not one per provider call** (`IExternalModuleProvider.HoldWorkingFolder`, a default method; `NativeModuleProvider` implements
   it with its existing `RunInInstallFolder`, which the scopes nest in). `TickExternalModules` runs its body inside it. A mod's call sees the same working folder it saw
   before (the install). The session's own code between provider calls now runs with the install folder as working folder; the code in the held body has no relative
   paths (checked by reading the body; not an audit of every helper it calls). Removes ~70 ms of 73-host work a frame.
2. **The wrapped lines of a canvas text are kept** (`CanvasUiRecorder.WrappedLines`: a memo by (text, size, width), at most 256 entries, cleared when the head's
   `MeasureText` is set; callers read the count and the lines only). The same text at the same size and width wraps to the same lines, so a text that does not change
   is measured once. Removes ~42 ms a frame in one dialog of one mod.

Not changed: the external-module view, the physics, the mod messages, the provider's calls and their results. The saved states, the exception counts and the altitude
are identical on base and branch.

## Remaining cost (the branch, `pad-idle`, laps on, `0844f59a`, after both fixes; 20.5 ms with the laps on)

- The provider's world tick, about 5.7 ms: the mods' `Update`/`FixedUpdate` messages (`SCANsat` Update 0.38 ms, the stand-in's `Assembly-CSharp` FixedUpdate 0.35 ms, the
  mod phases about 4.5 ms together) and the vessel-module steps.
- The GUI pass, about 2.6 ms: the canvas scan of every object (2,986 objects, 1.7 ms a frame, `CanvasUiRecorder.Record` walks them all each pass), the `OnGUI` sends 0.7 ms.
- The session's external step, about 2.2 ms: the views, the unloaded-vessel mirror and the host loop. Not named further.
- Allocation: about 0.73 MB a frame on the pad (`alloc.KiB-per-frame` 726 KB), 0.89 MB in a launch, against 0.13 MB and 0.28 MB with no mods (plan 1927). Not looked at here.

Next, if wanted: a cache of the root canvases (the scan of every object per GUI pass); the mods' own `FixedUpdate`/`Update` costs (per mod, plan 1927's list).

## Verification

- Timing: `harness-pad-idle.json` and `harness-launch.json`, run folder `<runs>` (outside the repo, deleted at the end). Both bases were built from their own worktrees
  (`dotnet build godot/Periapsis.Godot.csproj`, 0 warnings).
- Targeted tests: `modhost/Tests/WrapCacheTests.cs` (the same lines on a repeat; a new measure gives its own lines; a new width or size is its own entry) and the
  existing `CanvasLayoutTests` and `CanvasUiTests` (14 of 14 pass in `Periapsis.ModHost.Native.Tests`).
- Quick tier: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL=<install>` (result in the hand-back).
- Build: `modhost/Tests` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
- The laps are off by default: `PERIAPSIS_MOD_LAPS=1` is needed (with `PERIAPSIS_FRAME_PROF=1`) for any `ext.*`, `np.gui.*`, `gui.send.*` or `canvas.*` scope.
  (The canvas laps check the flag too; the `np.gui.*` laps read it once in `NativeModuleProvider`.)

## Not done

- The launch's 51 exceptions (above): a mod-side issue, not this plan's.
- The per-frame root-canvas scan and the mods' message costs (above).
