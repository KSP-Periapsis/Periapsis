# 1957: the Part update loop's allocation (launch, 55 mods)

**Status:** branch `1957-part-update-loop-alloc` (worktree from `origin/experimental-native-modssupport` at `4399b222`). Committed on the branch, not pushed. Cut goal met for the Part messages; the whole-launch figure fell by 36 %.

## Goal (from the brief)

Follow plan 1954. On the 55-mod launch, `Part.Update` and `Part.FixedUpdate` allocated 211.6 and 213.6 KiB a frame, constant to 0.1 KiB, while every per-module scope read 0 KiB. The cost is in our loop or dispatch around the module calls: `World.ForModules`, `EngineRuntime.Send` for the Part message, enumerators, closures, boxing, list copies. Narrow it with scopes, cut it, report KiB a frame before and after, A/B against the baseline, each run at least twice.

## 1. What the scopes said (diagnostic build, one run)

Behind `PERIAPSIS_PART_LAPS=1` (the frame profiler on), the loop of `ForModules` and the send of `EngineRuntime.Send` were split into laps (`ScopeLap`, since reverted: they are not in the branch).

| Lap | KiB a frame | Reading |
|---|---|---|
| `part.head`, `part.loop-control`, `part.probe`, `part.scope-key`, `part.pre-guard`, `part.guard`, `part.scope-end`, `part.skip`, `part.tail` | 0 each | the module loop allocates nothing |
| `send.lookup-and-muted` | 0 | the slot lookup and the mute test allocate nothing |
| `send.enter` (all messages, before the call) | 234.9 | the same figure as `send.leave` |
| `send.call` (all messages, the call) | 196.2 | the call's own allocation is the other behaviours' |
| `send.leave` (all messages, after the call, culture restored) | 234.9 | |
| `behaviour Part Update` | 211.6 | the Part share of the enter and leave steps |

So the Part allocation is in `Send` around the call, not in `ForModules` and not in the module calls. The enter and leave steps are the same size, which points at the culture pair each send sets and restores (`EnterModCulture` / `CurrentCulture = ...`). Plan 1954's removed culture experiment in `Guard` did not move the figure because `Guard` sets the value the culture already has.

## 2. Cause

A message send set `CultureInfo.CurrentCulture` to the invariant culture and restored the caller's culture, every send (plan 1615: the mod code runs under the invariant culture). A change of the thread's culture allocates; setting the value the thread already has does not. The launch thread's culture is not invariant, so each Tick send allocated on both the set and the restore.

`MessageCultureTests.Setting_the_culture_to_the_value_it_has_allocates_nothing_and_changing_it_allocates` measures it: over 2000 calls, a set to the current value allocates under 1 KiB in total, and a change pair allocates more than 64 bytes a pair.

## 3. Change

- `EngineRuntime.Tick` sets the invariant culture once, runs the tick (`RunTick`, the old body) and restores the caller's culture in a `finally`. The messages sent inside see the invariant culture already, and their own set is to the same value, which allocates nothing. `Send` is unchanged and still sets and restores when it is called outside a tick.
- `EngineRuntime.SendToAll` (the GUI pass) does the same once for the pass (`SendToAllUnderCulture`). It moved the GUI figure by 3 KiB only: the GUI pass's remaining allocation is elsewhere (section 5).
- No behaviour change inside a tick: the mod code runs under the invariant culture as before; host code that runs inside the tick now also sees it, and the caller's culture is restored when the tick returns.

## 4. Measurements

Launch, the 55 mods of plan 1891 in `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_FRAME_PROF=alloc`, `PERIAPSIS_PART_LAPS=1`, `PERIAPSIS_MOD_LAPS=1`, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_HARNESS_STALL_S=600`, `--max-fps 30`, `--audio-driver Dummy`, install read only, fresh `-saves`, `-content-settings` and `-game-settings` per run, one launch at a time. Base = the branch's start (`origin/experimental-native-modssupport` at `4399b222`), built with the same command. KiB a frame, mean after warm-up.

| Scope | Base run 1 | Base run 2 | Fixed run 1 | Fixed run 2 |
|---|---|---|---|---|
| total (`alloc.KiB-per-frame`) | 1,313.6 | 1,309.8 | 837.4 | 828.3 |
| `session-step` | 1,060.6 | 1,059.9 | 583.0 | 580.7 |
| `np.world-tick` | 603.5 | 600.2 | 127.2 | 125.2 |
| `np.gui` | 177.4 | 177.4 | 174.1 | 174.0 |
| `behaviour Part Update` | 211.6 | 211.6 | 0 | 0 |
| `behaviour Part FixedUpdate` | 211.6 | 211.6 | 0 | 0 |

The total fell by 476 to 481 KiB a frame (36 %). That is more than the Part messages' 211.6 KiB: the same culture pair was set and restored by every message in the tick, and the other Tick messages lost theirs too (`np.world-tick`, 476 KiB).

Frame time: the runs were `alloc` profiles (the profile adds cost) and are not a timing A/B. Mean after warm-up: base 25.93 and 24.91 ms; fixed 26.36 and 23.44 ms. Not repeated uncapped with `PERIAPSIS_FRAME_PROF=1`, so no timing claim is made in either direction.

## 5. What is next (not done here)

1. `np.gui` (about 174 KiB a frame) is not the culture pair: the GUI pass's own allocation is elsewhere (its `_behaviours.ToArray()` per pass and the OnGUI bodies). Scope it with laps like section 1.
2. The save-state boxing (`FieldInfo.GetValue`) and the mods' own behaviour allocations (FAR, MechJeb, KER; plan 1954 section 3) are unchanged.
3. The uncapped frame-time A/B with `PERIAPSIS_FRAME_PROF=1`, repeated.

## 6. Tests

- New: `modhost/Tests/MessageCultureTests.cs` (3 tests): a set to the current culture allocates nothing and a changing set allocates; a send under the invariant culture allocates nothing for the culture; a tick runs its messages under the invariant culture and gives the caller's culture back.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): see the hand-back for the counts.
- Build: `Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
