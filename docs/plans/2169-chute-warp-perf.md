# Plan 2169: a pod under an open chute at 5x physics warp turns the performance marker orange

**Branch:** `2169-chute-warp-perf`.

**Fixes:** nothing in `docs/plans/known-bugs.md` (the owner's report of 2026-12-03 had no entry). Leaves one entry there (the collector's pauses; see Not done).

## Problem

Owner, 2026-12-03, all mods, a fast desktop (RX 9070 XT): falling in a pod under an open parachute at 5x physics warp, the performance marker went orange. The marker (plan 1486) is
yellow/orange for `PhysicsTicksStretched` (a frame owed more ticks than the cap of 3 at 30 Hz, so each tick was stretched) and red for `PhysicsTimeSlowed` (time was dropped). At 5x and 30 Hz
the clock holds the warp with its normal ticks only while the frame is under about 20 ms (3 ticks of 33 ms, less the carry: 20 to 27 ms), stretches them up to 2x to about 40 ms, and drops time
beyond that. So "orange" means a frame, now and then, took over about 20 ms of real time, at a warp that runs 2.5 ticks of every per-tick cost in each 60 fps frame.

## Reproduction

New scenario `-harness physics-rate -rate-script chute-descent -site orbit` (`PhysicsRateCheck.PlaceInDescent`, `Boot`): a pod and one `parachuteSingle` (the `Kerbal 1` craft's first two parts, in a
craft file of the run's own), put 2500 m over the pad falling at 80 m/s relative to the ground, one stage press (arms the chute), `-rate-warp 5` (default). The chute really opens: semi-deployed at
0.2 s of sim time, deploying at 14 s, deployed at 22.7 s, cut on landing at 167 s (`chuteLog` in the JSON). The report gained `framesTicksStretched/TimeSlowed` (and the same after the first
5 s, the load's and the JIT's hitches left out), `frameTimesAfter5s`, the collector's counts, pause and allocation (`gcCollectionsGen0/1/2`, `gcPauseMsTotal`, `allocatedMiBInRun`,
`managedHeapMiBAtEnd`), `gcEvents` (generation, pause, bytes promoted of each collection), `stretchEvents`, and, with the profiler, `alloc.KiB-per-frame`, `gc.*` and `jit.*` scopes (so a
hitch can be told from a collection or a first-call compile). `PERIAPSIS_RATE_BUSY_MS=<ms>` spins that long in every frame: a stand-in, labelled in the report, for the work a player's frame has
that the scripted one has not.

Stock install and the standard 60-entry list (`PERIAPSIS_MODHOST_NATIVE=1`, `Kerbal Space Program Modded`, read only), `PERIAPSIS_FRAME_PROF=1`, no `--max-fps` (the frame came out at 10.0 ms: the frame cap the game
holds in a harness run, which I did not trace), 40 s of real time:

| | stock | modded |
|---|---|---|
| process time of a frame, mean (p95) | 0.91 ms (1.9) | 2.75 ms (4.2) |
| stretched / slowed frames after the first 5 s | 0 / 0 | 0 / 0 |
| stretched / slowed frames in the first 5 s (load, JIT) | 31 / 14 | 32 / 13 |
| allocation per frame (profiler mean) | 130 KiB | 380 to 430 KiB |
| collections in 40 s (gen 0 / 1 / 2) | 33 / 17 / 1 | 41 / 9 / 0 |
| collector pause in 40 s | 370 to 420 ms | 466 ms |

So on this machine the steady state does not reach 20 ms at all: the frame is 10 ms of cap, 1 to 3 ms of our own work. What does reach it is a hitch, and the hitches have a name:

- **The collector.** A collection every 2.7 to 3 s on stock (every second with mods), each a blocking pause of 6 to 10 ms (gen 0, about 3 MiB promoted) or 11 to 14 ms (gen 1, 3 to 10 MiB), up to
  19 ms; the heap is 1.4 GiB stock (1.3 GiB of it large objects) and 4.1 GiB with the mods. `PERIAPSIS_HITCH_MS` listed each pause under whatever scope was running (`landing.predict`,
  `fp.hull-rays`, `terrain.scheduler`, `hudr.readouts`, `pw.electrical-rails`, `sim.stepcore`: all allocate), the profile of allocation (`=alloc`) says who feeds it. The runtime's gen 0
  budget knob works only as an environment variable (`DOTNET_GCgen0MaxBudget=600000` cut the stock pauses to 6 ms at 5 times the collections; set in `runtimeconfig` it was not read: tried
  `System.GC.Gen0MaxBudget` and `System.GC.Gen0Size`, no change in the counts), which the shipped game cannot set before the runtime starts.
- **First calls.** `jit.compile-ms-this-frame` of 6 to 12 ms in the frames of the first landing look and the first facility probe.
- **The landing look** (`hud.landing-aids` > `landing.predict` > `lp.sample`, 256 samples of the path with a walk of every body's sphere): 570 KiB and 2 to 18 ms a look, about three looks a
  second, in an atmosphere where its result is dropped (`AirlessOnly`: a body with air shows no landing aids).
- **Mods, per tick (not per frame) at 5x:** the mods' GUI pass (`GuiPass`, a Layout and a Repaint call of every mod's OnGUI) ran in every physics tick (`np.gui`, 0.45 ms and 75 KiB a frame, 2.5
  passes a frame at 5x where the original draws once a frame), and the ReStock chute's canopy: `ChuteNodes.Apply` sampled all of the canopy's bones from the deploy clip (a dozen
  dictionaries of every bone) **every frame of an open chute**, 59 KiB and a slice of a millisecond a frame while the canopy holds the same pose for minutes (`pp.chute` 118 KiB a frame;
  `vessel-update` max 10.5 ms). Stock chutes have no bones and never paid it; this is the modded, chute-specific cost.

## Cause

At 5x physics warp and 30 Hz, a frame over about 20 ms is the clock's limit. The frame is short enough on a fast machine that nothing in the steady state gets there, but each collection
(6 to 14 ms) and first-call compile (6 to 12 ms) adds to a frame that already has a player's draw cost, and the rate of the collections is set by the allocation: 130 KiB a frame stock,
four times that with the mods, of which the open ReStock canopy (118 KiB), the mods' per-tick GUI pass (75 KiB) and the discarded landing look (14 KiB, 570 KiB at a time) were pure waste.
(The synthetic load below puts the frame where the owner's is likely to be, and shows the effect; the owner's own frame times were not measured.)

## Change

- `ChuteNodes.Apply` (godot): the skinned canopy's pose is written when the clip or its fraction changed (clip reference and fraction to 1e-12), not every frame; going to rest forgets it.
  The sampling is a pure function of the two (`ClipPose.SampleAll`), so the pose is the same bit for bit.
- `DemoFreePlaySession.ComputeLandingAids` (sim): no `LandingPrediction.Predict` for a craft inside the air of a body with an atmosphere, moving down, on a conic whose periapsis is under
  the body's radius (`FallingThroughAirOntoItsBody`, public for its test): the first thing such a path meets is this body's ground (the other spheres are far outside the air), a spot that
  `AirlessOnly` drops. Same result, no 570 KiB walk. A rising craft, one over the air, and a skimming pass are looked at as before. Node predictions and the burn cue are unchanged.
- The mods' GUI pass once per rendered frame: `IExternalModuleProvider.SetGuiPassDue(bool)` (default no-op), set by the session before each external step (`StepFrame` says false for every tick of a
  frame but its last; any step outside `StepFrame`, a test or the hub, says true), and `NativeModuleProvider.Step` runs `GuiPass` only when due. A provider never told runs it every step, as before.
- Harness: the `chute-descent` script, the report fields above, `PERIAPSIS_RATE_BUSY_MS`.

Tests: `LandingAids386Tests.A_fall_through_the_air_onto_the_body_needs_no_look_for_a_spot_the_atmosphere_rule_would_drop` (the four cases above); `ExternalGuiPassPerFrameTests` (a warped
frame draws after its last tick only, a step by hand draws, the flag does not stay).

## Outcome

Baseline: a worktree of `origin/main` with only the harness changes (`PhysicsRateCheck`, `Boot`), alternated with the branch, one launch at a time.

Modded, 40 s, no cap, the same descent (the profile's own numbers; `mb1`/`mb2` baseline, `mt1`/`mt3` branch):

| | baseline | branch |
|---|---|---|
| allocation in the run | 2020, 2017 MiB | 1528, 1524 MiB |
| allocation per frame (alloc profile) | 433 KiB | 303 KiB |
| collections in 40 s (gen 0, of which gen 1) | 41 (9), 41 (9) | 31 (10), 31 (12) |
| collector pause in 40 s | 466, 468 ms | 407, 388 ms |
| process time of a frame, mean (p95) | 2.77 (4.2), 2.75 | 2.46 (3.4), 2.47 |
| `np.gui` per frame | 0.45 ms | 0.32 ms |
| `vessel-update` per frame, max | 0.130 ms, 10.5 ms | 0.033 ms, 0.36 ms |
| `landing.predict` per frame, max | 0.089 ms, 18 ms | 0 |

Stock, 40 s: allocation 1065 and 1062 MiB against 1017 and 1015; process mean 0.911 and 0.903 ms against 0.855 and 0.852; frames over 25 ms 7 and 4 against 2 and 2.

With the synthetic frame cost of 9 ms (`PERIAPSIS_RATE_BUSY_MS=9`, modded, 60 s, the frame is 15 ms and the collector's pause takes it past 20 ms; two pairs):

| | baseline | branch |
|---|---|---|
| ticks-stretched frames after 5 s (yellow) | 13, 15 | 4, 11 |
| time-slowed frames after 5 s (red) | 0, 0 | 0, 0 |
| frames over 20 ms (clock fed) | 52, 62 | 14, 34 |
| collections / pause | 45, 46 / 447, 470 ms | 37, 35 / 424, 424 ms |
| allocation | 2225, 2219 MiB | 1801, 1733 MiB |
| wall frame mean | 15.27, 15.30 ms | 14.64, 14.71 ms |

So the change removes about a quarter of the allocation (a third with the ReStock chute) and between a quarter and three quarters of the yellow frames of a loaded frame, but not all: each remaining
collection still pauses 6 to 14 ms. The stretched-frame counts of the two pairs differ a lot between runs (13 and 15 against 4 and 11): read it as "fewer", not as a factor. Not reproduced: the
orange of the owner's own run (no frame of this machine's scripted run reaches 20 ms without the stand-in load), so whether the owner's pauses are the collector's is a finding of this plan's
numbers, not a confirmed match.

`-harness chute` (forced phases, modded list, `Kerbal 1`) passes as before: canopy scale against `ChuteCanopyPose` 9e-16 against 6e-16 (the harness frame times differ). Quick tier: Data 1395,
Sim 6361 (1 skipped), ModHost.Native 669 (8 skipped), 0 failed; the chute, landing-aid, physics-rate and tick-health classes with the install: 194 and 8 passed. Build: 0 warnings (sln and `godot/` with
`--no-incremental`).

## Not done

- The collector's pause itself (6 to 14 ms for 3 to 10 MiB promoted, 1.3 GiB of large objects stock, 4 GiB with mods) is a `known-bugs.md` entry with the measured numbers: a smaller young
  generation cannot be set from inside the process, and the allocation that feeds it is spread over many scopes (the per-tick mod step 80 KiB a frame, the terrain scheduler, the facility probe's
  hull rays 15 KiB a tick for a two-part craft, `sim.stepcore` 14 KiB a tick).
- A clock that spreads a one-frame hitch over the next frames (a bounded carry past the 3-tick cap) instead of stretching the ticks would hide a single pause from the marker and from the physics;
  that is the owner's design of 2026-11-04 (hybrid: stretch, then drop), so it is left as a question.
