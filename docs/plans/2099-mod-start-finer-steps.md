# Plan 2099: the mod start's loading text names what runs, in finer steps

**Owner feedback, 2026-11-28, after trying plan 2098 in the game:** "why does it say Firespitter 17/44 and then hang there for some seconds before it jumps back to loading planets a second time?"
and "Possible to cut the mods into smaller chunks and update text more often without it taking much longer. People do not mind loading screens if something is happening, even if it takes a
little bit longer."
**Fixes:** part of the plan 1841 known-bugs entry: rewrote its `Entering the space centre` bullet (the 75 ms slices, the "first unit of a slice" label and the "Setting up the bodies" text are gone from it).
Branch `2099-mod-start-finer-steps`, on `experimental-native-modssupport` (the native host is not on `main`).

## Problem

Plan 2098 ran the mod start in slices of about 75 ms and named the first unit of each slice. A slice held every unit that fit its budget, so the text named the first and the screen
stayed on it while the others ran. The log of plan 2098 (`mod start:` lines) shows the Firespitter case: after "Finishing mods: Firespitter (17 of 44)" the same slice ran the rest of the
finishing list, "Starting the planetary system" (one unit, 0.9 s, never announced) and the first body of the second body pass. The second body pass is the other half of the owner's question.

## The two body passes (investigated, nothing removed)

They are not the same work, so neither is redundant; only the text was the same ("Setting up the bodies: X (n of 32)" in both).

- **First pass, before any mod starts** (`NativeWorld.MirrorBodiesSteps`, called from `EnsureWorldSteps`): makes the 32 body stand-ins, sets radius, orbit and spin, and links the parents. Plan 1648 put it
  before the mods because the mods read the body list in their `Awake` (the aerodynamics mod's menu addon threw on an empty list). Measured with stopwatches in the pass (temporary, not committed): 4.86 of its
  4.9 s is one call, `fader.PeriapsisMainTexture = ...` in `NativeWorld.Body`, which makes the body's scaled-space renderer and with it decodes the body's colour map from the install
  (`ScaledSpaceTextures.For`); `AddComponent<CelestialBody>` is 0 ms, the setters 2 ms, the flat terrain stand-in 1 ms. Only the 17 stock bodies have a map (Laythe 1.66 s, Moho 0.44, Vall 0.41, Bop 0.41); the 15 added bodies cost 0 to 0.1 s.
- **Second pass, after the planetary system spawned** (`NativeModuleProvider.TerrainSteps`, called by the head's `SupplyTerrainSteps`): `EnsureTerrain` per body, with the head's terrain hook now supplied
  (`DemoFreePlaySession.SupplyExternalTerrain`): the flat terrain system of the first pass is measured against the real terrain (`PQS.PeriapsisMeasureRange`, 2.5 s in all, Ike 0.4 s, Minmus 0.35 s) for 32
  bodies, then `EnsureBiomes` for each (0.4 ms in all). The hook exists only once the session does, and the first pass must come before the mods
  and its terrain step must come after the head supplies the hook, so the order cannot be folded into one pass without changing what the mods see (a flat terrain system at the first pass is what plan 1636 wants:
  `HasSurface()` is "has a terrain system").
- **The third thing that looks like a pass is not:** the head's `provider.SupplySceneBodies(...)` after the start (the one-call form of `EnterModScene`) mirrors every body again: 1.0 ms, because `Body(name)` finds
  the body and only the setters run. It stays (it also sets `FlightGlobals.currentMainBody`).

So the two passes get two texts: "Preparing the bodies: X" or "Loading the surface map: X" (first, depending on whether the body has a map to decode) and "Shaping the terrain: X" (second), with "Mapping the biomes"
once for the maps.

## Design

- **A step with a text of its own always starts a frame** (`StagedWork.RunSlice(..., breaksBefore)`): after a unit is announced the slice ends before it runs, so the frame that is drawn names the unit that then runs.
  Only the turns of one wait share a frame (`ExternalStartStep.Continues`: the same text as the step before it), up to 40 ms (`PERIAPSIS_MOD_START_SLICE_MS`).
- **Finer units**, all in the order of the one-call start with the same statements, no change to what a mod sees:
  - the mod host's set-up (the world, vessel modules, the air; 0.10 to 0.16 s): "Preparing the mod host"; the part prefabs (0.13 s): "Building the part prefabs"; the former one-ms units "vessel modules",
    "atmosphere and state" and "body count hook" are no longer announced (a frame for 1 to 5 ms of work would cost more than it shows);
  - a mod's start: the wait for its tasks and coroutines (`ModLoadBarrier.RunFramesSteps`, the barrier as an enumerator with the same frames, order and end; its time bound counts only the barrier's own time)
    is its own step, "Waiting for X to settle (n of N)", announced only for the frames that found the mod busy; the same for the finishing phase;
  - the planetary system in three announced pieces ("Building the planetary system", "Starting the planetary system" where Kopernicus makes the planets, 0.47 s, and "Waiting for the planetary system mods" for
    the coroutine loop) and "Starting the menu mods" (0.3 s) - before, one unnamed unit and the menu inside the first terrain unit's frame;
  - the head's terrain set-up (the second mirror, the terrain hooks) is named "Preparing the terrain"; the terrain is "Shaping the terrain: X (n of 32)", the biome maps one unit.
- **The frames cost the drawing alone.** About 170 frames at the display's rate (a 60 Hz vsync is 16.7 ms a frame, the harness's 30 fps cap 33 ms) would add 1.5 to 3 s. The mod start therefore lifts the engine's
  frame cap and the vsync for its own frames and puts them back when it ends (`finally`); `PERIAPSIS_MOD_START_KEEP_FRAME_CAP=1` keeps the player's pacing (for a measurement). A frame then costs about 6 ms
  (1.1 s for 171 frames; the sum of the units is 10.3 s of the 11.4 s).
- **Progress** follows what each part cost: bodies 40 %, prefabs, mod starts 22 %, finishes 5 %, planetary system 8 %, terrain 19 % (`ExternalStartStep.Progress`, never backwards).
- Texts in all seven languages (`data/Strings/*.cfg`): `#PERI_boot_mod_host`, `_body_map_x`, `_mod_prefabs`, `_settling_mod_x`, `_building_the_planetary_system`, `_waiting_for_the_planetary_system`,
  `_starting_the_menu_mods`, `_preparing_the_terrain`, `_terrain_body_x`, `_mapping_the_biomes`; `#PERI_boot_starting_the_mods` is gone; `#PERI_boot_starting_body_x` now reads "Preparing the bodies" in English.
- **Not done, and why.** A body's colour-map decode (Laythe 1.7 s) is one call inside `Body`; splitting it would move the same work, not shorten the frame. Decoding the 17 maps on a worker ahead of the
  mirror pass would remove 4.8 s from the load (the decode needs no mod and no head state) but holds up to 17 x 16 MB until used; that is a plan of its own (known-bugs entry).

## Outcome

`-harness loading -loading-menu-wait 15 -quality 0 --max-fps 30 --audio-driver Dummy`, `PERIAPSIS_MODHOST_NATIVE=1`, the 59-folder `-mods` list of plan 2097 from the modded copy (44 have assemblies), temporary saves
and settings, machine to myself (steam, a browser and Discord were running). Baseline = `3d73f77b` (plan 2098) in its own worktree. Alternating runs; the first load of the scenario is the one measured (the scenario's
second load exits 1 with the known `ObjectDisposedException` in `Hud._Ready`, on both builds).

| | Baseline (4 runs) | Branch (5 runs) | Branch, the cap kept (1 run) |
|---|---|---|---|
| Whole load, menu to space centre ready | 30,134 / 30,270 / 30,300 / 32,019 ms | 30,640 / 30,695 / 31,008 / 30,781 / 34,138 ms | 32,592 ms |
| Mod start (`mod start: done`) | 10,704 / 10,615 / 11,452 / 11,939 ms | 11,200 / 11,241 / 11,614 / 11,008 / 11,741 ms | 13,091 ms |
| Frames in the mod start / changes of the text | 43 / 42 | 170 / 161 | 169 / 161 |
| Longest frame of the mod start | 1,655 / 1,662 / 1,670 / 1,793 ms | 1,735 / 1,691 / 1,753 / 1,625 / 1,813 ms | 1,671 ms |
| Longest gap between two text changes | 1,660 / 1,668 / 1,675 / 1,799 ms (Laythe) | 1,740 / 1,694 / 1,757 / 1,628 / 1,816 ms (Laythe) | 1,675 ms |
| Longest frame of the whole load | 3,751 / 4,273 / 3,734 / 3,899 ms | 4,345 / 4,253 / 4,203 / 4,503 / 3,982 ms | 3,875 ms |
| Frames over 100 ms in the whole load | 47 / 47 / 47 / 49 of about 310 | 44 / 42 / 44 / 43 / 48 of about 435 | 46 of 436 |

- The medians: whole load 30.29 s before, 30.78 s after (+0.5 s); mod start 11.08 s before, 11.24 s after (+0.16 s). With the harness's 30 fps cap kept, the 170 frames cost +2.0 s of mod start (the player's own
  vsync pacing at 60 Hz would be between). The longest gap between two text changes is unchanged, 1.6 to 1.8 s, now one honest unit (Laythe's map) with its own text; before, the text could be wrong for that long and longer
  (the Firespitter slice ran the rest of the finishing list, the planetary system and a body).
- Two of the nine branch runs had a stall of 10 to 20 s: one with the whole load doubled (61.7 s, the bootstrap 28 s, so before this code), one with a 14 s stall inside the menu's mods unit and 3 s in the planetary system (64.0 s, the
  cap kept). None of the four baseline runs had one. A first trial run with a screenshot request had two 2.6 s frames. Not reproduced in the other eight runs; the stalls are inside one unit or before the mod start, not in
  a frame the change added. Recorded in the known-bugs entry as unexplained.
- Mod state: the unique `WARNING: [modhost-native]` and `ERROR` lines are identical (diff of the sorted sets, run folder removed: 49 lines each); 182 or 183 warning lines, 45 `NullReferenceException`, 1 `ERROR`
  in every run; `planet pack: 32 bodies from the system node, 15 new` in both loads of every run. The `Exception` line count (406 to 518) varies with Godot's `at:` trailers in baseline runs alone.
- The screen: `Finishing mods: FerramAerospaceResearch (16 of 44)` at 95 % in the picture `mod-start-mid.png` (`PERIAPSIS_MOD_START_SHOT=<png> PERIAPSIS_MOD_START_SHOT_FRAME=100`), followed one frame later by
  "Waiting for FerramAerospaceResearch to settle (16 of 44)".

Tests: quick tier 568 + 1,388 + 6,257 passed (ModHost, Data, Sim); `StagedWorkTests` 4 new (a unit with a text of its own starts a slice, the turns of a wait share one up to the budget, the progress of the whole
order never goes back), `ModLoadBarrierBoundTests` 1 new (the stepped barrier runs the same frames and yields only after busy ones), the barrier, Kopernicus and spawn test classes (18, 94, 127) passed; `Periapsis.sln` and
`godot/Periapsis.Godot.csproj`: 0 warnings.

Not verified: the owner's own PC and mod set (the stall above is the one thing that did not repeat here); the picture of every one of the ten new texts (only the finishing and the settle text were seen); the
non-English texts by a speaker; a first scene that is not the hub (not staged).
