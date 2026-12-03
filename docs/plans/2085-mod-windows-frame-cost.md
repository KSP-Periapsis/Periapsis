# 2085: mod windows frame cost (Kerbal Engineer readouts, moho lander vs small craft)

**Status:** partly done. First pass: two changes that remove work the host repeated, one that is measured to make no difference. Second pass (below, "Second pass: main-thread profile"): a sampling profile of the main thread found the host's working-folder changes and the render read's part lookup; both fixed, the moho frame 4.28 to 3.79 ms and the small craft 1.54 to 1.24 ms. Third pass (every mod on): `activeInHierarchy` kept between
hierarchy changes and the message table read without a lock, the moho frame 7.97 to 7.00 ms unprofiled. Kerbal Engineer's own OnGUI is unchanged and still open.

## Method

- Harness `launch` (30 s, full throttle, `PERIAPSIS_LAUNCH_STAGE_EVERY=2` so the craft splits into several vessels), `PERIAPSIS_MODHOST_NATIVE=1`, modded install `KSP-modtest`, `-mods KerbalEngineer` (the mod set was empty without it, so the KER readouts never existed), `PERIAPSIS_HARNESS_PRESS_TOOLBAR=KerbalEngineer` (the KER rail button opens the readouts at 3 s, `pressedToolbar` in the JSON), `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_MOD_LAPS=1`, `PERIAPSIS_QUALITY=0`, uncapped fps (no `--max-fps`), `--audio-driver Dummy`, temporary `-saves`.
- Crafts: `moho lander.craft` (the owner's craft, from `C:\tmp\p2075-craft`) and the stock `Ships/VAB/Kerbal 1.craft` (small).
- Allocation: `PERIAPSIS_FRAME_PROF=alloc` on the moho craft.
- Frame times are the harness mean after warm-up. Run-to-run noise is about 10 % (the moho craft read 5.85 and 5.96 ms in two runs of the same build).

## Results (ms per frame, harness scope means, mean of the after-warm-up frames)

| Run | Frame mean | p95 | ext.provider-step | session-step | np.gui.onGUI-send | mod KER OnGUI | mod.phase.update-loop | mod.phase.fixed-update-loop | alloc KiB/frame |
|---|---|---|---|---|---|---|---|---|---|
| moho, before (run 2) | 6.04 | 11.6 | 1.53 | 3.11 | 0.41 | 0.32 | 0.24 | 0.30 | 266 |
| moho, after (run 1) | 5.85 | 11.5 | 1.32 | 2.95 | 0.34 | 0.32 | 0.21 | 0.23 | 266 |
| moho, after (run 2) | 5.96 | 12.0 | 1.34 | 3.01 | 0.32 | 0.31 | 0.22 | 0.24 | 265 |
| small, before (run 2) | 3.37 | 10.6 | 0.41 | 0.93 | 0.13 | 0.10 | 0.06 | 0.07 | 106 |
| small, after (run 1) | 3.30 | 9.9 | 0.40 | 0.93 | 0.11 | 0.11 | 0.06 | 0.07 | 105 |
| small, after (run 2) | 3.93 | 12.7 | 0.47 | 1.09 | 0.13 | 0.12 | 0.08 | 0.07 | 106 |

Before numbers are from the first KER-enabled runs on the unchanged branch (`moho3`, `small1`). The `small` before run is the same build as `small1`.

Ratio moho / small in the frame mean: 1.8x (before) and 1.6 to 1.8x (after). The owner's 90 vs 300 fps (3.3x) is not reproduced here.

## Findings

1. **The gap is in the mod's own code, not in our window layer.** The KER readouts' own OnGUI costs 0.32 ms for the moho craft against 0.10 ms for the small one, and its update and fixed-update phases cost about 4x as much. Those costs grow with part count because KER reads per-part data through our stand-ins.
2. **The OnGUI pass walked every behaviour in the world.** `SendToAll` copied and walked the whole behaviour list (1,263 for the moho craft, 358 for the small craft) on every GUI pass and every tick phase. Only a few behaviours have OnGUI or Update. The walk grew with part count.
3. **KER's timer is real time, not our clock.** KER's assemblies reference `Stopwatch` and `DateTime` (its `SimulationDelay`, `RequestSimulation`, `TryStartSimulation`). They do not reference `Time.time`, `realtimeSinceStartup`, `unscaledTime` or `frameCount`, so our clock stubs do not feed KER's timer. KER's simulation cadence was not measured directly (a per-second counter would need a hook into KER's methods). The cost numbers above are what it runs at under our host.
4. **`realtimeSinceStartup` called `Process.GetCurrentProcess()` on every read.** That allocates a process object and queries the OS each time. No KER call reads it, but other mods may.
5. **Allocation is 2.5x the small craft (266 vs 106 KiB a frame).** Most of it is in the provider step (102 KiB a step) and the session step (169 KiB a step), not in the GUI pass. The GUI pass itself allocates 43 KiB a frame, and trimming its per-pass key copies did not move the total.

## Changes

- `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`: a candidate list per message kind (FixedUpdate, Update, LateUpdate, OnGUI), built from the tick's or pass's snapshot and rebuilt only when a behaviour joins or leaves the list (`_behavioursVersion`). Send order and the live and started checks are unchanged. The GUI pass walks only the OnGUI behaviours.
- `modhost/Stubs/UnityEngine.CoreModule/Objects.cs`: `realtimeSinceStartup` reads the process start once (`ProcessStart`), not per call. Same value.
- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`: `EndPass` reuses its present set and stale-key list (`PresentScratch`, `StaleScratch`, `DropAbsent`) instead of allocating them each pass. Same window bookkeeping.

## Not done

- KER's own OnGUI and update work (0.3 ms moho, 0.1 ms small) is the bulk of the gap. It runs through our stand-ins per query, so the next step is to count the stand-in calls per frame (for example `EditorLogic.SortedShipList`, which copies the part list on every read) and cache the answers that do not change in a frame.
- The provider step (1.3 ms moho) and the session step (about 3 ms moho) allocate 100 to 170 KiB a step. This was not traced below the step level.
- `pw.nearby` (0.40 ms moho vs 0.09 ms small) and `nb.step-debris` (0.31 vs 0.07 ms) scale with part count in the core sim, not in the mod layer.
- The KER simulation cadence (how many times a second its simulation actually runs) is not measured.

## Tests

- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines. ModHost.Native 548 passed, 8 skipped; Data 1,391 passed; Sim 6,243 passed, 1 skipped; 0 failed.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.

## Second pass: main-thread profile (2026-11-27, the owner's desktop)

### Method

- Same harness settings as above, on another machine (16 threads, Radeon RX 9070 XT). The modded install was a temporary copy holding `Squad`,
  `SquadExpansion`, `KerbalEngineer`, `ReStock`, `ReStockPlus` and ModuleManager (`-mods ReStock,ReStockPlus,KerbalEngineer`: the moho craft has ReStock
  parts). The moho craft is the owner's `moho lander.craft` (70 parts), copied out of the save; the small craft is the stock `Kerbal 1`.
- A CPU profile: `dotnet-trace collect -p <pid> --profile dotnet-sampled-thread-time --duration 00:00:00:20` on the harness process during a moho
  launch (`PERIAPSIS_LAUNCH_SECONDS=1500`, so the process outlives the trace; a trace whose process exits first has no method names), converted with
  `dotnet-trace convert --format speedscope`, and the main thread's stacks summed per method (inclusive wall time; the sampler counts blocked time too).
- **The harness runs one physics tick per frame** (a harness frame is 1/high-rate seconds), so a per-frame read that skips its work when no tick ran
  saves nothing in the harness. In play at about 230 fps on a 30 Hz tick, about 7 of 8 frames take that skip; the numbers below understate it.

### Findings

1. **The working-folder scope was about 19 % of the main thread's wall time** in the profile (3.8 s of 20 s). Every provider entry the head calls
   (`InstallFolderScope`) read the working folder, asked the file system whether the install folder exists, and set the working folder twice (each a
   file-system call under the OS's process-wide lock). The head calls `Particles()`, `ToolbarButtons()` and `RenderObjects()` every frame; their
   folder changes were 3.25 s of the 20 s, while their own work was a few milliseconds. None of them runs mod code or opens a relative path when
   nothing changed (they return the kept list, or compare recorded button state).
2. **The render read's part lookup was 84 % of the read.** `ReadRenders` called `GetComponentInParent<Part>()` for each renderer on each step (a walk
   up the parents with a component scan at each level), mostly for the parts' own model renderers that it then skips.
3. **Kerbal Engineer's own time is its readout window's OnGUI** (489 ms of the 20 s, all inside the GUI pass): `GUILayout.Label` measuring text through
   the head's font (`Font.GetStringSize`, 33 % of it: its numbers are new strings every pass, so the 4,096-entry width cache misses) and the window's
   element list growing (30 % in the profile; presizing the list from the last pass measured no change in `mod KerbalEngineer OnGUI`, 0.241 vs 0.243 ms,
   so it was not kept).

### Results (ms per frame, harness scope means, after warm-up)

| Run | Frame mean | p95 | mod-renders | mod-particles | gui.layer-process | pose-nodes | ext.provider-step | session-step |
|---|---|---|---|---|---|---|---|---|
| moho, before | 4.28 | 7.75 | 0.71 | 0.16 | 0.49 | 1.38 | 1.30 | 2.43 |
| moho, folder scope only | 4.18 | 7.82 | 0.67 | 0.12 | 0.33 | 1.29 | 1.30 | 2.41 |
| moho, both changes (run 1) | 3.85 | 7.17 | 0.38 | 0.12 | 0.32 | 1.00 | 1.24 | 2.38 |
| moho, both changes (run 2) | 3.79 | 7.26 | 0.38 | 0.12 | 0.32 | 1.04 | 1.25 | 2.30 |
| small, before | 1.54 | 5.58 | 0.21 | 0.16 | 0.26 | 0.70 | 0.29 | 0.57 |
| small, both changes | 1.24 | 5.35 | 0.06 | 0.03 | 0.10 | 0.42 | 0.27 | 0.54 |

Moho / small in the frame mean: 2.8x before, 3.1x after (the fixed per-frame costs the small craft also paid went away). `mod-renders` is inside
`pose-nodes`. Allocation is unchanged (421 / 120 KiB a frame).

### Changes

- `modhost/Runtime/NativeModuleProvider.cs`: `InstallFolderScope` asks the file system whether the install folder exists once per root (`RootExists`),
  not on every entry. `Particles()` and `RenderObjects()` open the scope only after their "nothing changed" return; `ToolbarButtons()` opens it only to
  rebuild the list. `ReadRenders` keeps the part above each renderer (`_renderParts`) while `Transform.ParentVersion` and `GameObject.ComponentVersion`
  are unchanged, and looks a destroyed part up again; with `RenderReadCache` off it looks up every time, as before.
- `modhost/Stubs/UnityEngine.CoreModule/Objects.cs`: `Transform.ParentVersion` counts every reparent (the one place `_parent` is set).
- `modhost/Tests/RenderReadCacheTests.cs`: `A_renderer_moved_to_another_part_is_read_under_the_new_part` (a reparent to another part, then that
  part destroyed).

### Not done (second pass)

- Kerbal Engineer's text measuring: its readout numbers miss the width cache every pass, and each miss is a call into the head's font. A cheaper
  measure (for example per-glyph advances for digit strings) changes how the head measures text, so it needs its own check against the drawn widths.
- The other provider entries still change the working folder twice per call (`GuiPass`, the step, `TakeHiddenObjectChanges`,
  `TakeWarpStopRequest`). The step and the GUI pass run mod code and need it; the two `Take` calls do not, but did not show in the profile.
- `ReadRenders` still walks to the part for each renderer to ask whether a mod made it (`ModMadeBelow`, 6 % of the read).
- `session-step` (2.3 ms moho vs 0.54 small) and `pose-nodes` (1.0 vs 0.42) are the largest remaining gaps; most of the session step is the core sim
  and the mod tick (`np.world-tick` 0.64 vs 0.14, of which the update and fixed-update loops are about 0.2 ms each beyond the named behaviours' own time).

### Tests (second pass)

- Targeted: `dotnet test modhost/Tests/... --filter "FullyQualifiedName~Render|FullyQualifiedName~Toolbar|FullyQualifiedName~Particle|FullyQualifiedName~Folder"`:
  38 passed, 13 skipped (install-backed tests that want a modded install), 0 failed.
- Quick tier: three `Passed!` lines. ModHost.Native 550 passed, 8 skipped; Data 1,391 passed; Sim 6,248 passed, 1 skipped; 0 failed.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Harness: `launch` with KER open, moho and small crafts, as in the table.

## Third pass: every mod on (2026-11-27)

### Method

- A temporary full copy of the owner's modded install (57 folders: every `GameData` folder but `Squad` and `SquadExpansion`, plus
  `ModuleManager.4.2.3.dll`, all named in `-mods`), the moho craft, KER opened by the toolbar press, `PERIAPSIS_LAUNCH_STAGE_EVERY=2`.
- **The comparison is unprofiled** (no `PERIAPSIS_FRAME_PROF`): the frame profiler times every mod message (a mark, a lap and a dictionary update per
  send), which inflates exactly the tick loops being measured. Baseline: a worktree of `585960c9` (before both passes), run alternately with the branch.
- A CPU trace as in the second pass. **The sampler is biased:** `dotnet-sampled-thread-time` takes a thread's stack at a GC safe point, and a lock
  acquire is one, so `Monitor.Enter` (19 %) and `PollGCWorker` (15 %) read far larger than they cost. Its hot spots were checked with the frame profiler
  before and after each change; the lock-free message table (below) moved the tick loops by less than run-to-run noise.

### Results (ms per frame after warm-up, unprofiled, all mods, moho craft)

| Run | Frame mean | p95 | frames over 50 ms | worst frame |
|---|---|---|---|---|
| baseline 1 | 8.13 | 13.7 | 5 | 155 |
| branch 1 | 6.90 | 12.6 | 4 | 169 |
| baseline 2 | 7.81 | 13.6 | 5 | 174 |
| branch 2 | 6.94 | 12.5 | 4 | 164 |
| branch 3 (final code, with the destroy fix) | 7.15 | 12.4 | 7 | 157 |

Mean of the means: 7.97 to 7.00 ms (12 %). The long frames are the stagings (every 2 s) and vary from run to run either way.

Profiled scopes (frame profiler on, so inflated, before the third-pass changes vs after): `mod-renders` 0.83 to 0.59, the fixed-update loop 1.43 to
1.34, the update loop 1.04 to 0.94, `np.world-tick` 2.84 to 2.63 ms. With every mod on the mods' own messages add up to about half of each loop
(FerramAerospaceResearch FixedUpdate 0.34 ms, the stand-in parts' FixedUpdate and Update 0.2 ms each, MechJeb 0.09, SCANsat 0.08).

### Findings

1. `Renderer.PeriapsisHolding` walked the parents of every live renderer (every part model renderer) on each render read for `activeInHierarchy`, and
   the tick loops did the same walk for each behaviour in each phase (`Live`).
2. `MessageCache.Slot` (read for every message sent) took a lock on every call, though the slot is made once.
3. Reparents happen in bursts (part models built for new vessels at a staging, destroys, prefab copies; 2.4 a frame on average in this run, almost
   all at the stagings): a cache keyed by a global hierarchy counter holds between stagings. Parent sets that name the parent the transform already
   has were 0.05 a frame.

### Changes

- `modhost/Stubs/UnityEngine.CoreModule/Objects.cs`: `GameObject.activeInHierarchy` keeps its answer while `Transform.ParentVersion` and the new
  `GameObject.ActiveVersion` (an object's own active state changed) are unchanged, stamped with both in one 64-bit field (a read on another thread
  sees a whole stamp). `ParentVersion` no longer moves for a parent set to the parent the transform already has.
- `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`: `MessageCache.Slot`, `Find` and `FlagsOf` read a concurrent dictionary without a lock and
  lock only to make a missing entry. A destroyed object, a destroyed transform and the end of a world move `ActiveVersion` (an independent review found
  that a kept answer outlived a destroy there; the walk stops at a destroyed transform). `FlushScopes` reports `mod.reparents`, `mod.active-changes`
  and `mod.component-changes` per frame.
- `modhost/Stubs/UnityEngine.CoreModule/Rendering.cs`: `PeriapsisHolding` tests the renderer type before the object's activity.
- `modhost/Tests/ActiveInHierarchyTests.cs`: an ancestor switched off and on, a move under an inactive parent and back, a parent set to the one it has,
  a destroyed root and a destroyed transform in a chain.

### Not done (third pass)

- The tick loops' per-message cost outside the mods' own code (about half of each loop with every mod on) is not explained further: what is left per
  send is the started-set test, the slot lookup (a tuple key with a string hash), the mute test, the culture set (a no-op set, plan 1968) and the phase
  strings. Measuring it needs a lap that does not itself cost per send.
- A staging rebuilds part models and destroys objects, which drops every kept answer for that frame. A per-subtree invalidation would keep the rest.

### Tests (third pass)

- Targeted (`ActiveInHierarchy`, `TransformCycle`, `Render`, `Hierarchy`, `Message`, `Toolbar`): 54 passed, 19 skipped (install-backed), 0 failed.
- Quick tier: three `Passed!` lines. ModHost.Native 554 passed, 8 skipped; Data 1,391 passed; Sim 6,248 passed, 1 skipped; 0 failed.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
