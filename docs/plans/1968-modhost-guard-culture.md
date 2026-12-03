# 1968: the modhost's per-step culture changes (one pass, not one per call)

**Status:** branch `1968-modhost-guard-culture` (worktree from `origin/experimental-native-modssupport` at `537719fc`, plan 1964). Committed on the branch, not pushed.

## Goal (from the brief)

Plans 1957 and 1964 found that setting `CultureInfo.CurrentCulture` allocates each time the value changes (the culture is an async-local), and fixed the tick, the GUI pass and the save state's field walk. Find every other per-step path in `modhost/` that changes the culture per call, make each set the invariant culture once per pass instead, and restore the caller's culture after. Mods still run under the invariant culture. Measure, two runs each alternating with a baseline, on the 58-folder launch; trace the 2.19 KiB residual in `ext.host.save-state` if cheap.

## 1. Where the culture was changed per call

`EngineRuntime.Guard` set the invariant culture and restored it for every guarded call. Inside a tick (`Tick`, `SendToAll`) the culture is already invariant, so the set does nothing and costs nothing. Outside a tick on the launch thread (not invariant) each guard was a change pair, and so an allocation. The per-step callers outside a tick:

| Caller | Per | Change |
|---|---|---|
| `NativeModuleProvider.Autopilot` `RunFlyByWire` (flight input callbacks) | step, per callback | pass around the chain |
| `NativeModuleProvider` `ModSurfaceAuthority` (`GetPotentialTorque` of each mod module) | step, per module | pass around the loop |
| `NativeModuleProvider` `Readouts`, `EditorReadouts`, `Fields` (the part windows' fields) | call, per field | pass around the loop |
| `NativeModuleProvider` `SetWheelBrakes` | change of brake, per event | pass around the loop |
| `NativeWorld.Tick` (vessel module refresh before `Runtime.Tick`) | step | pass around the whole tick |
| `Part.ForModules` (`World.cs`) | call, per module, outside a tick | pass around the module loop |
| Stub events (`EventVoid`, `EventData<...>` `Fire`) | fire, per handler | pass around the handlers; zero handlers return first |
| Stub `GameObject.SendMessage` (2 overloads), `Behaviour`'s `InvokePersistent` | call, per behaviour | pass around the loop |

Load-time and change-only callers (vessel load, a part's module load, a mod's contract save) still call `Guard` per call. They are not per step; they are left.

## 2. Change

- `EngineRuntime.EnterModCulturePass()` returns a `ModCulturePass` struct. When the thread is already invariant it returns the default (nothing set, nothing restored, no allocation). Otherwise it sets the invariant culture and `Dispose` restores the caller's.
- `Guard` uses the pass. `Tick` and `SendToAll` use it too (same behaviour as before). `Send` and `Step` keep their set-and-restore, which is a no-op inside a tick.
- The sites in section 1 take a pass around their loop. A pass is entered only where the loop can guard something (the event handlers check the count first).
- **Residual in `ext.host.save-state` (2.19 KiB, 70 calls).** `SaveState` declared `List<StubNode>? saved` and captured it in a lambda (`Guard(() => saved = _host.Save())`). The compiler allocates the closure object when the scope of the captured local is entered, so every step paid about 32 bytes per host call, changed or not. The guarded call moved into `SaveHostState()`, and the closure exists only there. The figure fell to 0 (section 3).

## 3. Measurements

Launch: the standard `-mods` list of `modhost/README.md` (58 folders, 2 DLLs), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_FRAME_PROF=alloc`, `PERIAPSIS_MOD_LAPS=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30`, `--audio-driver Dummy`, install read only, fresh `-saves`, `-content-settings` and `-game-settings` per run, one launch at a time. Baseline = `origin/experimental-native-modssupport` at `537719fc` built with the same command. KiB a frame, mean after warm-up (`harness-launch.json` first block of each scope).

| Scope | Base 1 | Base 2 | Branch 1 | Branch 2 | Mean base | Mean branch |
|---|---|---|---|---|---|---|
| total (`alloc.KiB-per-frame`) | 999.69 | 961.40 | 970.29 | 951.62 | 980.5 | 961.0 |
| `session-step` | 728.52 | 718.95 | 718.87 | 713.68 | 723.7 | 716.3 |
| `np.world-tick` | 132.98 | 123.42 | 126.52 | 121.85 | 128.2 | 124.2 |
| `np.gui` | 386.45 | 385.33 | 385.71 | 385.01 | 385.9 | 385.4 |
| `ext.host.save-state` (KiB, 70 calls) | 2.19 | 2.19 | 0 | 0 | 2.19 | 0 |

Reading. The total fell by about 20 KiB a frame (2 %) and session-step by about 7 KiB (1 %), and the save state fell by its full 2.19 KiB. The two baseline runs differ by 39 KiB on the total (4 %), so the total's change is within run-to-run spread; the save-state change is exact. Most of the culture pair on this launch was already removed by plan 1957 (the tick), so the per-step passes here cost little more than that. No frame-time claim is made: the runs are `alloc` profiles.

## 4. Tests

- `modhost/Tests/MessageCultureTests.cs`, three new cases: a guarded call under the invariant culture allocates nothing over 2000 calls; a pass runs its guards under the invariant culture and gives the caller's culture back; a pass on the invariant culture allocates nothing.
- Targeted (`MessageCultureTests`, `PersistentFieldWatchTests`): 18 of 18 passed.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines: Data 1347; ModHost.Native 400 passed, 7 skipped (397 before, plus the 3 new); Sim 6216 passed, 1 skipped. 0 failed.
- Modhost with the corpus (`PERIAPSIS_MOD_CORPUS` set to the mod-test install): 43 failed, 517 passed, 8 skipped (568). The baseline on the same install and machine: 43 failed, 514 passed, 8 skipped (565). The failing tests are identical by name in both runs (a diff of the two lists is empty); none is in the culture or save-state code. They are pre-existing, and their cause is outside this plan.
- Build: `Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors. A first build of the new struct gave two CS8632 (nullable annotation in a non-nullable file); fixed before the final builds.

## 5. Not done, named

- The guards in load-time and change-only paths (section 1, last paragraph) still set the culture per call. Not per step, so not changed.
- `Readouts`, `EditorReadouts`, `Fields` and the event `Fire`s allocate a closure per guarded call (`() => value = f.GetValue(m)`, `() => h()`): a capture, not a culture change, and outside this plan's scope (KIS input and harness are plan 1967; MechJeb is plan 1965).
- The 43 corpus failures listed above are not investigated here.
