# Plan 2098: the native mod host's mod start under the loading screen

**Owner decision, 2026-11-28:** "it would be nice if the loader loaded mods over multiple frames and say in the loader which mod it is loading."
**Fixes:** part of the plan 1841 known-bugs entry: removed from it the "one frame of 11.6 to 12.4 s ... Not split per mod yet" bullet text and "Owner decides whether the bootstrap or the mod start is split across frames" (rewritten to what is left).
Branch `2098-mod-start-over-frames`, on `experimental-native-modssupport` (the native host is not on `main`).

## Problem

Plan 2097 measured it: with `PERIAPSIS_MODHOST_NATIVE=1` and the 59-folder mod set, the loading step "Entering the space centre" is one main-thread frame of 11.6 to 12.4 s. Its stack is
`Boot.EnterHub` -> `EnterModScene` -> `SupplyModSceneBodies` -> `NativeModuleProvider.SupplySceneBodies` -> `EnsureWorld` -> `StartModsOneByOne` -> `BarrierFrames` -> `NativeWorld.Tick`: the
first provider call makes the world and then runs every mod's loading addons (`Awake`, `Start`), coroutines and post-load hooks inline. The loading screen cannot draw, the window looks frozen, and it
names no mod.

## Design

The mod start is already a loop of independent units (plan 2008): per mod, in `NativeModLoader.FolderOrder`, a "starting" phase (instant and every-scene addons made and started, then barrier frames until the
mod is quiet), and after all of those, per mod a "finishing" phase (post-load hooks, barrier frames). The work between two units is nothing but the loop; the statics a unit leaves (scene readings, the
task scheduler and the coroutine hold) are the ones the next unit sets again. So the loop is turned into an enumerator, with no change to its body:

- **Provider (modhost).** `EnsureWorld(...)` becomes `EnsureWorldSteps(...)`, an `IEnumerator<ExternalStartStep>` holding the old body; it yields before the world's set-up, before each mod's starting phase,
  before each mod's finishing phase and before the planetary system. A yield announces the unit that runs when the enumerator is advanced next (the convention of `LoadStep`). `EnsureWorld` runs it to the end, so every
  existing caller (a flight's first spawn, the editor, tests) behaves exactly as before. `StartModsOneByOne` is an enumerator the same way.
- **New seam (`sim/World/ExternalStagedStart.cs`).** `IExternalStagedStart { WorldStarted; StartWorldSteps(bodies) }` is how the head asks for the first start in pieces; `StagedWork.RunSlice` advances an enumerator
  until a time budget is spent (at least one unit). The provider's `StartWorldSteps` gives the pending bodies as `SupplySceneBodies` would (plan 1648: mirrored before any addon starts) and wraps each advance in the
  install-folder scope (a scope cannot span a yield: it changes the working folder).
- **Head.** In `LoadSteps`, after the "Entering the space centre" step and before `EnterHub()`, `ModStartSteps` runs the enumerator in slices of 75 ms of work (`PERIAPSIS_MOD_START_SLICE_MS`), and yields a `LoadStep` for each
  slice: text `Starting mods: <mod folder> (n of N)`, then `Finishing mods: ...`, then `Starting the planetary system`, with the bar moving from 0.90 to 0.97 by `ExternalStartStep.Progress`. The label names the first mod of the
  slice (the one about to run when the frame is drawn). The existing loading-step mechanism and `UiTheme` styling are used; no new control. `EnterHub` then runs as before; its `SupplySceneBodies` finds the world started.
  The hub's first real frame comes after the whole load (`_loadComplete`), so no input or physics runs while mods are starting.
- **Why slices and not one mod to a frame.** 59 mods x 2 phases is 118 units; a frame of the capped harness costs 33 ms (60 fps: 16 ms) and most units are a few ms, so a frame each would add 2 to 4 s (10 %) to the
  load. A slice is about 75 ms, so the screen redraws about 13 times a second and the frame overhead is small. A single slow mod still holds its frame alone.

The first measurement (before the body and terrain units below) showed the 11.6 s frame was 4.7 s of `NativeWorld.MirrorBodies` (making a body runs the mods' code for it: 0.1 to 1.7 s each, Laythe 1.7 s), 2.6 s of the
hub's terrain supply (`SupplyTerrain`: a terrain system per body, same reason), 0.9 s of the provider's space-centre scene start, and only about 3.3 s of mod `Awake`/`Start`. So two more per-body seams were added:

- `NativeWorld.MirrorBodiesSteps` (an enumerator; `MirrorBodies` runs it to the end) yields before each body; the world's start yields one unit per body (`ExternalStartPhase.Bodies`, text `Setting up the bodies: Laythe (12 of 32)`).
- `IExternalStagedStart.SupplyTerrainSteps(supply)`: `supply` is the head's `session.SupplyExternalTerrain(provider)`; with `_deferTerrain` set, `SupplyTerrain`/`SupplyBiomes` only set their hooks, and the bodies' terrain (then
  biome maps) is made a body at a time. The head calls, before the terrain, the same `SupplySceneBodies` and `SupplyAtmosphere` that `EnterModScene` calls first, so the order of the first supply is unchanged; the later
  one-call supply in `EnterModScene` finds the terrain made (the second pass is cheap).

### What stays in one frame, and why

- **One mod's phase** (its addons made and started, its barrier ticks to quiet: `BarrierFrames`, at most 4 s) is one unit: the barrier is the mod's own ordering guarantee (plan 2008), and ticking the world
  across Godot frames would let the head's frames sit between a mod's ticks. The slowest are ReStock 0.44 s, FerramAerospaceResearch 0.27 s, EnvironmentalVisualEnhancements 0.16 s, TweakScale 0.15 s.
- **A body** (0.1 to 1.7 s) and **the world's other set-up** (config database and the loader, vessel-module attach, light prefabs: about 0.1 s each) are units of their own.
- **`SpawnPSystem` plus the menu's addons** after the last mod (Kopernicus makes the planets there, 0.9 to 1.4 s) stay one frame: they read and write the same statics as the units.
- **`EnterHub`** after the staged start (1.3 s: the provider's space-centre scene start 0.96 to 1.3 s, the hub's own work) stays one frame; it is the largest unit left with the planetary system's.
- **A flight or editor that starts first** (not through the hub) still starts the mods on its first provider call in one frame: only the hub's load is staged. Later loads find the world started and do nothing.
- **`InstallIfEnabled`** (4.3 s, the first part of "Loading the game's data", before the bootstrap) is not touched: it is the longest frame of the whole load now (4.3 to 4.5 s).

## Risks

- A mod's `Awake` that depends on a head frame between two mods would now see one (it saw none). The loading screen frames run no provider call, so the only difference is wall time between units (the
  mods' own background tasks already ran during the barrier's `Thread.Sleep`).
- The provider's statics (`HighLogic` scene readings, scheduler and hold) stay set across frames until the enumerator ends. Nothing but the head's loading frames runs in between; nothing reads them.
- The enumerator abandoned (a failed load) leaves the statics set; its `finally` runs on `Dispose` (`ModStartSteps` disposes it).
- The label names the first mod of a slice, so a slow mod can be shown under the name of one of the ones just before it (at most a few). A smaller `PERIAPSIS_MOD_START_SLICE_MS` makes it exact at the cost of frames.

## Outcome

`-harness loading -loading-menu-wait 15 -quality 0 --max-fps 30`, `PERIAPSIS_MODHOST_NATIVE=1`, the modded copy with the 59-folder `-mods` list of plan 2097 (44 of them have assemblies), temporary saves and settings,
machine to myself. Baseline = `experimental-native-modssupport` (aed0f0f6) built in its own worktree and run the same way; branch runs alternate with it in time, not strictly.

| Modded, native host | Baseline | Branch (2 runs) |
|---|---|---|
| Whole load, menu to space centre ready | 30,508 ms | 31,362 / 30,780 ms (+1 to +3 %) |
| "Entering the space centre" | one frame of 11,511 ms | 42 frames; longest unit-bound frame 1.68 to 1.72 s (Laythe's body); 46 / 50 frames over 100 ms in the whole load (13 before) |
| Mod start itself (log `mod start: done`) | inside the 11.5 s frame | 10.85 to 10.89 s over 42 frames (bodies 5.0 s, mods 3.4 s, terrain 2.6 s, planetary system 0.9 to 1.4 s) |
| `EnterHub` (after the start) | | 1.34 to 1.37 s, one frame |
| Longest frame of the whole load | 11,511 ms | 4,348 to 4,504 ms (the install call before the bootstrap, not changed) |
| `Exception`/`WARNING: [modhost-native]` lines in the log | 408 / 183 | 521 (113 more `at:` trailer lines Godot prints for the same warnings) / 183, the same 45 `NullReferenceException`, 1 `ERROR`; identical warning texts apart from the run folder |
| Kopernicus bodies | `planet pack: 32 bodies` | the same, 32 bodies set up one by one on the loading screen |

Stock (native host on and off): 6,375 / 6,130 ms whole load, no mod start (no mods), unchanged.

The loading screen: `Starting mods: EnvironmentalVisualEnhancements (15 of 44)` (picture `mod-start-mid.png` in the run folder, taken with `PERIAPSIS_MOD_START_SHOT=<png>`; frame 20 of 42; the bar shows 94 %), before it
`Setting up the bodies: Laythe (12 of 32)`, after the mods `Finishing mods: Firespitter (17 of 44)`, `Starting the planetary system`. Every announcement is also a log line `mod start: <text> (<ms> in)`, and a unit over 100 ms
is logged as `mod start: slow unit ... [<mod or body>]: <ms>`. The label names the first unit of the slice (about 75 ms of work, `PERIAPSIS_MOD_START_SLICE_MS`), so a slow unit can sit under the name of one of the few before it.

The second load of the scenario still exits 1 with the `ObjectDisposedException` in `Hud._Ready` (known, separate; the same on the baseline).

Not verified: the owner's own PC and mod set; that every mod's own behaviour after the load is identical (the warning set, the NRE count and the body count are; no mod screen was compared); a flight or editor that is the first
scene (not staged); the second-load path with the world already started beyond what the scenario's editor and launch loads show (they ran: editor 270 ms and space centre 250 to 290 ms provider scene starts).
