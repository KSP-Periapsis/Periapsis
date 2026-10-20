# 420 - Loading screen, ladder hold offset, EVA onto the ladder

**Status:** DONE (2026-10-20). Godot head and shared `sim/` and `data/` (Unity frozen, ADR-017). Branch `420-loading-ladder`. Builds on plans 214 (ladders), 362 (hatch), 345/367/401 (warm-ups, prefetch, JIT warm-up, PerfLog) and 412 (the menu planet scene).

## Goal (owner)
1. Loading a save, a new game's hub, the editor and a launch show a loading screen (bar, current step) over the menu's planet scene instead of a frozen window, until the scene is ready; load times reported before and after.
2. An EVA crew member on the Mk1 pod's ladder hangs about 0.5 m from it: find the placement error, check every part with a ladder.
3. Going EVA from a part with a ladder next to its hatch starts the person on the ladder (as the original); parts without one keep the hatch exit.

## 2. The ladder: no placement error, a hold offset
Measured over the install (`LadderHold420Tests`, 38 ladder boxes in 26 parts, including `ladder1` at rescaleFactor 1.25): the boxes are placed right. The collider is a grab zone standing 0.06 to 0.23 m in front of the rungs and hull on its `-SideB` face (36 of 38; the two others are a thin cabin box and a one-step sphere). Plan 214 held the person half the box width + their 0.35 m radius + 0.05 m out of the climb axis (0.65 m for the stock 0.25 m capsule), so the figure hung about 0.55 m off the rungs.
- `EvaLadder.HoldOutMetres = 0.05` (centre 0.05 m out of the axis; a chest is about 0.2 m deep), `OutwardFace = 3` (always `-SideB`, the open side, as the hatch faces; a person who walks up from the side still faces the rungs), `HoldPoint(volume, t, face)`.
- Letting go moves the sphere out until it is 0.05 m clear of the host's part boxes (`ClearOfHost`), so the free step does not start in contact.
- Pictures (`eva -site pad -eva-script ladder`, Kerbal 1, side view): before, a visible gap of about half a metre; after, the figure against the pod.

## 3. EVA onto the ladder
`LadderAtHatch`: the exiting part's hatch point (plan 362) within `HatchLadderReachMetres = 0.3` of a usable ladder box of the same part (all 23 stock parts with both are 0 to 0.09 m apart, `LadderHold420Tests`) puts the person at the axis point nearest the hatch, up along the axis, facing the rungs, holding it from the first step. Retracted telescopic ladders and parts without a hatch or ladder keep the plan 362 exit. `DemoFreePlaySession.EvaStartsOnLadder` (default true) lets a script switch it off: the eva scripts other than `ladder`, the rover check, and five sim tests that measure the plain exit or the fall do. `ScienceCheck`'s eva script lets go of the ladder to stand on the ground.

## 1. Loading
**Staged load.** `Boot._Ready` became the iterator `LoadSteps` (a `LoadStep` is announced, then its work runs on the next advance); `LoadingScreen` (`Ui/LoadingScreen.cs`, canvas layer 90: title, step, bar, percent) drives one advance a frame, so the window keeps drawing. The session (`FlightSessionBootstrap.Create`) and the save point are read on worker threads. Without a screen (a scripted run, or `PERIAPSIS_LOADING=off`) the same steps drain at once in `_Ready`, the old behaviour. The screen stays until `WatchReady`: three frames posed, the space centre built, the terrain settled; the sim and keys are held meanwhile. A refused save returns to the menu with the reason (`Leave`). The menu planet scene lives in a `SubViewport` of its own (`BootFlow.AddBackdrop`) so it can stay visible behind the screen while the flight scene is built in the main viewport; during a load it moves to layer 89, above every game screen.
**Transitions.** The assembly building / hangar open and the launches (craft picker, editor) run behind the same screen (`Boot.BeginTransition`, `Boot.Loading.cs`): work one frame after the screen, ready when the scene is (`InteriorReady`, `LaunchSettled`). Going back to the space centre is a few milliseconds and shows no screen.
**Warm-up off the main thread** (all switched off by `PERIAPSIS_LOADING=off`):
- `BootstrapData` (sim): the install-wide reads of a session (body catalogue, part catalogue, densities and costs, Physics.cfg, drag cubes, localization, science/crew/tech definitions, abundance, surface objects, and the part models' ladders, hatches and RCS directions, `PartModelData`) run on threads of their own and are kept for the process; `Preload` at the start menu. `ElevationPrefetch` does the same for the height and biome maps (mutable, taken once).
- `ModelExtractCache`: the ladder, hatch and RCS reads share one extraction of each part model while a build runs.
- `SpaceCentreNodes`: the facility prefabs are extracted by one worker thread ahead of the build (the extractor is single-threaded; it is idle once the first build is done, so plan 417's rebuilds extract in the frame as before) and the build runs on a 40 ms frame budget behind the screen (6 ms in play).
- `SharedBodyTextures` (texture index once per process), `JitWarmup` started at the first moment instead of at the load, `EditorInterior` budget raised behind the screen.
**Instruments.** `LoadTimeline` writes one line per load (`load 'x': ready in N ms; longest frame; steps; main-thread work`), also with the screen off; `PerfLog` gets load events. The `loading` scenario (see `godot/README.md`).

## Load times (`-harness loading -loading-menu-wait 10`, quality 0, 1280x720, a laptop shared with other agents: runs differ by 1 to 2 s, so ranges of two to four runs)
| Load | Before (`PERIAPSIS_LOADING=off`) | After | Longest frame before / after |
|---|---|---|---|
| New game to the hub | 10.2 and 12.0 s | 6.7, 6.9, 7.6 s | 4.4 and 5.4 s / 1.9 to 2.4 s |
| Saved game (Kerbal X on the pad) | 6.7 and 9.0 s | 4.5, 4.5, 6.3 s | 2.7 and 3.8 s / 1.4 to 2.1 s |
| of which the session data | 3.5 to 3.8 s (hub), 2.2 to 2.9 s (save) | 0.2 to 0.4 s, 0.1 to 0.2 s | |
| Editor opened | 0.4 to 0.7 s | 0.9 to 1.2 s | |
| Launch from the editor | 0.7 to 0.9 s | 0.8 to 0.9 s | |

The editor and launch take a few tenths longer behind the screen (two frames before the work, the screen itself); they no longer stop the window. What is left of the hub load is the first frame's shader compilation and first-use work in the engine (a 1.5 to 2 s frame), the stepped space-centre build and the terrain.

## Verification
Tests: `HatchLadder420Tests` (7), `LadderHold420Tests` (2, corpus), `BootstrapData420Tests` (7, corpus: reads at once equal reads in sequence, part models, a session from preloaded data equals one from serial reads, cache lifetime, a failing read), `EvaLadder214Tests` updated. Full run: Data 1351 of 1351; Sim 2748 with three tests (`Splash411`, `Science405`, `Messages364`) that went EVA from a laddered pod and now switch the ladder start off, 38 of 38 after. Harness: `loading` passes (screen up for every load, steps named, bar never back, planet scene behind the menu loads, gone at the end, a refused load returns with the message), `eva` `ladder`, `hatch`, `ground`, `chute` pass, `science -science-script eva`, `hub`, `boot`, `funds`, `inbox`, `quicksave` pass; `eva` `orbit` fails its figure check on `origin/main` too (a crew-prefetch timing dependence, not this plan).

## Not done
Terrain and shader compilation of the first frame are not warmed ahead; the bodies of the scene are still created in one frame; a quickload (F9) shows the screen over a plain dark backdrop (there is no menu scene in flight).
