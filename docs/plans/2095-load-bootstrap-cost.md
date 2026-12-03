# Plan 2095: the session bootstrap's cost on the load's critical path

**Branch:** `2095-load-bootstrap-cost` (from `origin/main` f237a420). Task doc: `2095-load-bootstrap-cost-task.md`. Not pushed, not merged.

## Goal

Shorten the loading screen's first step ("Loading the game's data", the session bootstrap) without changing anything the game computes. The owner's reading (2026-11-28, gaming PC, every mod on): a cold start to the space centre takes
39 s and the screen sits at "Entering the space centre" for a while.

## Problem

Known-bugs (plan 1841's entry, on the native-host branch only) put the bootstrap's cost on the laptop with the full mod set at: height and biome maps 12 to 16 s, body overlays 9 to 14 s, bodies 6 s, session 8 s
(of it "remaining part data" 7.8 s, nine `BuildByPartName` passes), patches 3.7 s. The bootstrap runs on a pool thread behind the loading screen (`Boot.LoadSteps`), and most install reads are already read ahead at the start menu
(`BootstrapData.Preload`, `ElevationPrefetch.Start`, plans 420 and 1505). What is left on the critical path is whatever the load thread still does itself after the read-ahead is done.

## Method

`-harness loading -loading-menu-wait 10` (15 for the modded install), `-quality 0`, `--max-fps 30 --audio-driver Dummy`, temporary saves and settings, a baseline worktree of `origin/main` run alternately with the branch.
`[Periapsis] session bootstrap (ms)` and `session create (ms)` lines (laps added for this plan, below), `load '...': ready in` for the whole load. Stock install (`E:\SteamLibrary\steamapps\common\Kerbal Space Program`) and,
as a second reading, the owner's read-only modded copy (`Kerbal Space Program Modded`, 64 GameData folders, 1,554 parts) with the 59-folder `-mods` list of plan 1841, **without the native host** (it is not on `main`: no
Kopernicus bodies, no body overlays, no `EVE`). The owner's own set was not measured.

New laps: the bootstrap's `height and biome maps` is split into the wait for the read and `elevation sampler`; `part catalogue` into wait and log replay; the session's `remaining part data` into `drag cube and extent joins`,
`solar panel data`, `panel fans`, `sun catcher surfaces`, `deployed hulls` and the rest.

## Findings (before)

Stock, menu wait 10 s (the read-ahead long finished):

- `height and biome maps` 657 to 781 ms although the maps were read 10 s earlier: the read is done, the **sampler is built on first use** (`BodyElevationCatalog.Sampler`: height bindings, the small moons' flats and topography
  rasters, 0.8 s) by the load thread, with everything else waiting. This is the "height and biome maps" step of the known-bugs entry: the lap includes `.Sampler`.
- `session` 200 to 295 ms, of it the **deployed hulls 103 ms and sun-catcher surfaces 15 ms** (they read the part models again, serially, on the load thread: the same model reads the preload's `PartModelData` already makes
  beside the ladders and hull points). The other eight `BuildByPartName` passes are 0 to 12 ms together on the stock catalogue (516 parts) and 36 to 70 ms on 1,554 mod parts: they are not the cost; the model reads are.
  The 7.8 s of "remaining part data" in the owner's set is these model reads (fans, surfaces, deployed hulls of a mod set's panels, antennas, radiators), not the catalogue passes.
- Modded only: `part catalogue ... log replay` 520 to 780 ms. The read's 860 informational lines (one per GameData folder, one per unimplemented module, ...) are replayed through the head's log one call each
  (0.6 ms a call in the editor build).
- Loading the game's data (the screen's first step): stock 1,086 to 1,281 ms, modded 2,258 ms (two runs).

Not in the bootstrap, found on the way (head side, not changed): after "Entering the space centre" the first hub frame is one 2.6 to 2.9 s frame (`[hub] frame 2676 ms`, scopes sum 8 ms; the rest is draw, shader compile
and JIT: plan 1505 saw the same). The loading screen shows the last label ("Entering the space centre") for the whole frame, which is the stall the owner describes; its label time in the timeline reads 50 to 100 ms because the
timeline names the step by what is shown when the frame ends ("Preparing the planet 2.7 s"). With mods the frame is longer (plan 1841: the space centre's nodes and textures, 29 s on the owner's set).

## Changes (none changes what is computed)

1. `ElevationPrefetch.LoadWithSampler`: the read-ahead builds the sampler on its own thread (also the parallel path of the bootstrap). The sampler is the one the catalogue always gave; a failure while building is left to the
   load's first use. Test: `An_elevation_catalogue_read_with_its_sampler_answers_as_one_whose_sampler_is_built_on_use` (2,400 random points on bodies 4, 5, 7, 9, 15, 16: availability and height equal).
2. `PartModelData.SolarPanels` and `DeployedHulls`: the panel table with its fans and surfaces and the deployed hulls are read by the preload's `PartModelData.Build` on a task of its own beside the other model reads
   (same extraction cache), and `DemoFreePlaySession.Create` takes them when given (otherwise it builds them as before). Tests: `Deployable_geometry_read_ahead_equals_the_serial_build` (serial and parallel build against the
   serial chain, every entry and every hull point), plus the existing `A_session_from_preloaded_data_equals_one_from_serial_reads`.
3. `BootstrapRead.Replay` hands the informational lines to the log in one call (a line each in the text); the warnings still go one by one. Test: `A_replay_batches_the_infos_into_one_call_and_keeps_every_line_and_warning`.
4. The new laps stay (cheap, they are what found the above).

## Outcome

Seconds of the first loading step and the whole load (`ready in`), three runs each, baseline (`origin/main`) then branch, alternating, shared machine.

| | Stock before | Stock after | Modded before | Modded after |
|---|---|---|---|---|
| Loading the game's data (ms) | 1,091 / 1,124 / 1,086 | 223 / 224 / 224 | 2,258 / 2,258 | 758 / 724 |
| Bootstrap laps, sum (ms) | 1,000 to 1,250 | 200 to 300 | 2,200 | 700 |
| Whole load, menu to space centre ready (ms) | 10,376 / 10,256 / 10,218 | 9,143 / 9,213 / 9,376 | 11,351 / 11,350 | 9,915 / 9,869 |

Per lap, stock (ms): height and biome maps + sampler 657 to 781 to 0 (the sampler's 390 to 810 ms now run on the read-ahead thread); session 203 to 224 to 74 to 83. Modded: `part catalogue` 521 to 247 (the rest is the
~40 warnings, one call each with a C# backtrace), session 774 to 264, `remaining part data` 695 to 81, sampler 0 on the load thread (1,317 ms on the read-ahead).

The whole load moves by about as much as the first step (0.9 to 1.5 s); the rest of the stock load (9.2 s) is the head: the 2.6 s first hub frame, the space centre's build (1.6 s) and the terrain settle (3.5 s), unchanged.

Memory: the read-ahead holds the same tables a little earlier; no new retained data.

## Not done, and options for the owner

- **The 2.6 to 2.9 s first hub frame (the stall at "Entering the space centre").** A shader and pipeline warm-up of the hub's materials while the bootstrap runs (draw a hidden mesh per material off screen under the loading
  screen), or splitting `EnterHub`'s first frame across frames. Both touch the head and the loading screen's design; this plan only measured it.
- **Splitting the bootstrap across frames under the loading screen** (owner design choice, 2026-11-28): the bootstrap already runs off the main thread, so the loading screen redraws during it; a split matters for the head's
  main-thread work (the 29 s "Entering the space centre" of the modded set), not for the bootstrap.
- Config database (4.1 s) then part catalogue (1.2 s) then computed drag cubes (3 s) then part models' mesh boxes is the modded read-ahead's serial chain (8.6 s); it matters only to a player who presses Continue within
  about 9 s of the menu. Drag cubes of 700 mod parts were already made parallel by plan 1505.
- The 40 warnings of the part-catalogue replay (about 5 ms each with the stack the head attaches) stay: they are warnings by design.
- Kopernicus bodies (bodies 6 s, overlays 9 to 14 s) are on the native-host branch, not on `main`; not measured, not changed.

## Verification

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,378 passed, Sim 6,207 passed (1 skipped, the ReStock-dependent test that skipped before). Targeted, install-backed: `BootstrapData420Tests`
(11 passed, 4 new), the bootstrap, solar, deploy, hull and elevation test classes (259 passed, 1 skipped). Builds of `Periapsis.sln` and `godot/Periapsis.Godot.csproj`: 0 warnings. `-harness loading`
ran to the end on the stock and the modded install in every measurement (the hub, the editor and the launch loads).

## On the mod branch (native host) - plan 2097

Branch `2097-mod-load-times` = `experimental-native-modssupport` (0f91be6b) + a no-ff merge of this branch (one conflict, `DemoFreePlaySession.Create`: kept the preloaded/serial split above and applied the mod branch's `ExternalModules.WithoutSuppliedSolar`, plan 1617, to the preloaded table and in the serial path after the fans; it is a pure key removal, so it equals removing before the surfaces were read). Same method as above (`-harness loading -loading-menu-wait 15 -quality 0`, `PERIAPSIS_MODHOST_NATIVE=1`, the 59-folder set from the modded copy, temporary saves and settings), branch and baseline (`experimental-native-modssupport` alone) alternating, three runs each, machine to myself. The first load of the scenario is the owner's cold start (menu to space centre). The scenario itself exits 1 after its second load on both builds (an `ObjectDisposedException` in `Hud._Ready` once the launch load finishes); the first load, the one measured, is complete.

Quick tier 567 + 1,388 + 6,248 passed (ModHost, Data, Sim), `BootstrapData420Tests` 10 passed, 0 warnings in `Periapsis.sln` and `godot/Periapsis.Godot.csproj`.

| First load, modded, native host (ms) | Before (3 runs) | After (3 runs) |
|---|---|---|
| Whole load, menu to space centre ready | 34,135 / 33,708 / 33,815 | 35,104 / 33,136 / 32,898 |
| Loading the game's data | 13,790 / 12,891 / 12,835 | 12,586 / 11,821 / 11,890 |
| Entering the space centre (one frame) | 11,185 / 11,500 / 11,542 | 12,354 / 11,644 / 11,691 |
| Session task of the bootstrap (`session` lap) | 8,051 / 7,393 / 7,446 | 8,136 / 7,230 / 7,102 |
| `height and biome maps` lap | 496 / 517 / 625 | 0 / 0 / 0 (sampler built on the read-ahead) |
| `part catalogue ... drag cubes` lap | 517 / 517 / 517 | 4 / 4 / 4 (the log replay 150 to 180, own lap) |
| Start menu shown after engine start | 3,096 / 1,313 / 1,321 | 2,961 / 2,291 / 1,639 |

| Stock, native host on (ms) | Before | After |
|---|---|---|
| Whole load | 10,047 | 9,077 |
| Loading the game's data | 1,103 | 240 |
| Entering the space centre / first hub frame | 127 / 2,533 (Preparing the planet) | 117 / 2,499 |

Result: the cuts of this plan carry over (stock 1.1 s to 0.24 s for the first step; modded about 1.1 s of 13.2 s), but they are small next to what the native host puts on the same path. The whole modded load moved by 0.2 s on the mean of three, inside the noise of a run (about 1 s). The 39 s of the owner's gaming PC is the same shape as these 34 s.

Where the modded cold start goes (this machine, mean of the three branch runs; ms):

- **12.1 s "Loading the game's data"**: about 4.3 s of it is `NativeModuleProvider.InstallIfEnabled` on the main thread before the bootstrap starts (new log line `load step 'Loading the game's data' (ms)`: install call 4,317, session task 7,547), then the session task. The bootstrap's own `bodies` lap is 13 to 98 ms: the Kopernicus bodies are not made on the load thread at all, they come in the hub step below.
- **Inside the session task, 6.8 to 7.1 s is one first call**: `WheelPartData.BuildByPartName` (lap `wheel data`, new). Its first part (a B9 adapter) calls `WheelPartData.ColliderWheelSource` (plan 1799), which is `NativeModuleProvider.ColliderWheelOf` and asks `SuppliesModule`, whose first call runs `LoadedLoader()`: the native layer's whole assembly load of the mod DLLs, 5.9 s inside that one call (measured with a stopwatch around the call, a later part costs 26 ms or less, and the time did not change with a 45 s menu wait, so it is not waiting on another thread). Before this branch's split the 8 s sat inside `remaining part data` (the baseline reads 7.3 to 8.0 s there, the same call). The plan 2095 read-ahead cuts (deployable geometry, sampler) are therefore invisible in this step: `drag cube and extent joins` is 4 to 9 ms and `solar panels and deployed hulls (preloaded)` 19 to 22 ms.
- **11.6 to 12.4 s "Entering the space centre"** is one main-thread frame: `Boot.EnterHub` -> `EnterModScene` -> `SupplyModSceneBodies` -> `NativeModuleProvider.EnsureWorld` -> `StartModsOneByOne` -> `BarrierFrames` -> `NativeWorld.Tick`: every mod's `Awake`/`Start` runs inline (Kopernicus, FAR, EVE, TweakScale and so on), with 174 logged mod exceptions after it, each with a stack (`ReflectionTypeLoadException` 43, `NullReferenceException` 40, `Kopernicus.Templates` initialiser 15, `ICommAntenna` 12, `PQS.relativeTargetPosition` 10). Stock's first hub frame is 2.5 s for comparison. After it: preparing the planet 2.8 to 3.5 s, space centre 1.6 to 1.9 s, terrain 3.4 to 3.7 s (the stock values are the same, apart from the mod's own part).
- Read-ahead (menu time, off the critical path once the menu has been up about 12 s): config database 6.2 s, part catalogue 7.2 s, drag cubes 10.9 s, part models 11.2 s, elevation sampler 2.1 s, `body overlays: 9 cloud layers on 5 bodies, read in 4,360 to 4,790 ms`. A player who presses Continue sooner waits for the rest of this chain.

Not verified: the owner's own PC and set (the numbers are this machine's); that `LoadedLoader` could be started at the menu (it needs the provider installed and the install folder scope, which the menu's provider already has: a read-ahead of it on a pool thread is the first thing to try, the 5.9 s would then leave the load thread); a per-mod split of `StartModsOneByOne` (the profiler's scopes did not cover it); the Kopernicus height/biome maps of the known-bugs entry (12 to 16 s on the laptop) did not appear as a load-thread cost here (`height and biome maps` 0 after the read-ahead, 496 to 625 before); the other two loads of the scenario (editor 3.1 to 3.2 s, launch 2.5 to 2.7 s, both modded, unchanged).
