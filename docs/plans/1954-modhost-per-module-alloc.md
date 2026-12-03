# 1954: per-module allocation of the part messages (launch, 55 mods)

**Status:** branch `1954-modhost-per-module-alloc` (worktree from `origin/experimental-native-modssupport` at `220d428d`). Committed on the branch, not pushed. The cut goal is **not met**: no own allocation was cut. What the measurement settled is in section 3.

## Goal (from the brief)

Follow plan 1952. On the 55-mod launch the `Assembly-CSharp` `FixedUpdate` and `Update` scopes allocate about 210 KiB a frame each, and `FieldInfo.GetValue` boxing about 74 KiB. Add per-module attribution inside `ForModules` (behind the part-laps switch), find which modules or stand-in calls allocate, cut the largest that are ours. Report KiB and ms a frame, A/B against origin, repeated.

## 1. Changes (diagnostics only; no behaviour change)

1. **Per-module scope in `Part.ForModules` (`modhost/Stubs/Assembly-CSharp/World.cs`).** With `PERIAPSIS_PART_LAPS=1` and the frame profiler on, each module call is a scope keyed `module <assembly> <type> <message>`. The key is built once per module type and message (`ModuleScopeKey`, two dictionaries), so the scope adds no string per call. The scope wraps the guarded call and nests inside the message's own scope.
2. **Per-behaviour-type scope (`modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`).** `MessageSlot.TypeScopeKey` (`behaviour <type> <message>`), made once per slot, is added beside the assembly scope when `PERIAPSIS_PART_LAPS=1`. This is what located the allocation (section 3).
3. **Scope helpers.** `EngineRuntime.ScopeStart()` (static, 0 without a sink) and `ScopeEnd(key, start)` (instance) let code outside the engine use the profiler's clock, as `ForModules` does.

Tried and reverted: skipping the `CultureInfo.CurrentCulture` set/restore in `Guard` when the culture is already invariant (the set looked allocating). The allocation did not move (section 3), so the change was removed.

## 2. Measurements

All runs: `-harness launch`, the 55 names of plan 1891 in `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods`, install `KSP-modtest` (read only), `PERIAPSIS_QUALITY=0`, `PERIAPSIS_HARNESS_STALL_S=600`, `PERIAPSIS_MOD_LAPS=1`, `--max-fps 30`, `--audio-driver Dummy`, fresh `-saves` and `-content-settings` per run, one launch at a time, run folders under `C:\tmp\p1954-runs`. Base = origin `220d428d`, built from a detached worktree with the same command; branch = this branch.

Allocation, `PERIAPSIS_FRAME_PROF=alloc` (KiB a frame, mean after warm-up), one run each:

| Scope | Base (`base-a1`) | Branch (`br-a1`) |
|---|---|---|
| total (`alloc.KiB-per-frame`) | 1,301.5 | 1,307.2 |
| `session-step` | 1,058.3 | 1,060.3 |
| `tick.science` | 969.6 | 971.3 |
| `np.world-tick` | 600.4 | 602.0 |
| `ext.host.save-state` | 73.8 | 73.8 |
| `np.gui` | 176.6 | 176.6 |
| `mod Assembly-CSharp FixedUpdate` | 213.6 | 213.6 |
| `mod Assembly-CSharp Update` | 211.6 | 211.6 |

Frame time, `alloc` profile (not a clean timing run; the profile adds cost), one run each: base mean 21.33 ms, 2 frames over 50 ms; branch mean 23.47 ms, 6 frames over 50 ms. Not repeated, so no timing claim is made in either direction. The brief's uncapped A/B with `PERIAPSIS_FRAME_PROF=1` was not run.

## 3. Attribution (branch with the scopes, `attr2`)

`behaviour` scopes, KiB a frame, the rows that matter:

| Behaviour (message) | KiB a frame | Whose code |
|---|---|---|
| `Part` `Update` / `FixedUpdate` | 211.6 / 211.6 | ours (`Part.ForModules`) |
| `FARFlightGUI.FlightGUI` `FixedUpdate` | 68.0 | FAR (the mod) |
| `MuMech.MechJebCore` `OnGUI` | 64.7 | MechJeb (the mod) |
| `KerbalEngineer.Flight.FlightEngineerCore` `Update` | 23.5 | KER (the mod) |
| `FARFlightGUIDrawer` `OnGUI` | 11.6 | FAR (the mod) |
| `MuMech.MechJebCore` `FixedUpdate` | 10.1 | MechJeb (the mod) |
| `FARAeroPartModule` / `GeometryPartModule` `FixedUpdate` | 9.8 each | FAR (the mod) |

Inside `Part.ForModules`, the per-module scopes read 0 KiB for every active module type (10 types, `ModuleGimbal`, `ModuleEnginesFX`, the FAR modules). So the module calls themselves allocate nothing measurable, and the 211.6 KiB of `Part.Update` and `Part.FixedUpdate` is not in the module calls.

Open: the figure is identical to a tenth of a KiB across base, branch and every attribution run (213.6406 and 211.6406), and the culture experiment did not move it. That points at a fixed per-frame cost on the `Part` path rather than at a code path a change could cut, but this is not established. Candidates not yet tested: the `PartModuleList` enumeration and the `MechJebStateProbe.Before` call in `ForModules` outside the module scopes, and the `Part` message dispatch in `EngineRuntime.Send`.

The mods' own allocation shows up in their behaviour scopes (FAR, MechJeb, KER): 68, 65, 24, 12, 10 KiB. Those run as the mods wrote them and are not ours to cut.

## 4. Goals

- **Attribute the 211 KiB per-frame figure: partly met.** It is the `Part` message path, and not the module calls. The mods' large contributors are named.
- **Cut the largest own allocation: not met.** Nothing cut; the candidates at the end of section 3 are unmeasured.
- **Save-state boxing (`FieldInfo.GetValue`, about 74 KiB): not touched.** The plan's brief asked for it only as context.
- **Frame time A/B repeated: not met** (one run each).

## 5. What is next

1. Split the `Part` path: time and allocation of the `ForModules` loop outside the module calls (the enumeration, the probe call, the `Guard` entry), one run each under `PERIAPSIS_PART_LAPS=1`.
2. If the figure stays on the `Part` path with no module call in it, look at `EngineRuntime.Send` for the `Part` message (the slot lookup, the watchdog and culture around the call).
3. The uncapped frame-time A/B, repeated 2x per build, with `PERIAPSIS_FRAME_PROF=1`.

## 6. Verification

- Build: `Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): ModHost.Native.Tests 376 passed, 7 skipped; Data.Tests 1,347 passed; Sim.Tests 6,214 passed, 1 skipped, 1 failed: `LandingPredictionEncounterSkipTests.A_prediction_on_a_star_orbit_costs_next_to_nothing_and_finds_no_landing` (11.67 ms a call against its limit, under load from the harness runs). It passes when rerun alone (2 of 2). The change touches no Sim code.
- No new tests: the added code is diagnostic and gated by `PERIAPSIS_PART_LAPS`.
