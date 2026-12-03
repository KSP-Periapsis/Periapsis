# 1841: the modded editor run that stalls at the launch, and the 60 s start

**Status:** on branch `1841-launch-stall` (from `1839-ker-editor-overlay`). Committed, not pushed, not merged.

Continues plan 1839 (`docs/plans/1839-ker-editor-overlay.md`, Open: "the launch step's wait and the flight load in a run with a stack dump").

## Problem

With the full modtest set (59 GameData folders, native host), `editor-part-mods -mods-tweakscale` (`PERIAPSIS_TWEAKSCALE_PART=B9_Adapter_SM1`, value 2.5)
wrote its checkpoint after the reload, then never reached the flight. Ten minutes later no final JSON. Startup was slow too.

## Cause: the launch was refused, and the harness waited for a flight

No hang in the game. The launch button ran `VesselEditor.Launch()`, which returned at its first refusal:

- `EditorCrewAssignment.LaunchRefusal` (plan 832): "Cannot launch: nobody is aboard and the craft has no probe core, so nothing could control it."

The scenario's craft is one `B9_Adapter_SM1` (a structural adapter, no seat, no probe core). The refusal is a status-line note only (`Note`, `LastNote`),
so no launch file was written (`editor launch file` is absent from the run's log), no `LaunchFromHub` event was logged, and the harness's launch step
(`Flight is { HubActive: false } && VesselCount == 1`) waited for the scenario's ten-minute cap. The stack-dump idea was not needed: the log and the
checkpoint answer it. The screenshot of the reloaded craft shows one part, 31 kg, and no crew or probe.

The 1839 finding "the stall happens with zero overlay exceptions" is explained the same way: the overlay exceptions were never the blocker.

## Fix (harness only; the product's refusal is correct)

`godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`:

- Before the save, a `probeCoreOcto_v2` is stacked on the root's `node_stack_bottom` (the same placement `AddTweakScaleStackScript` uses for a fuel tank), so the
  saved and reloaded craft is launchable as a player's would be.
- Before the press, `LaunchRefusal() ?? CrewLaunchRefusal()` is written to the report as `launchRefusal`; a refusal ends the run at once with that text.
- The launch step fails after `LaunchStartSeconds` (300 s) without a flight, and writes `lastNote` (the editor's last status line) into the report.

No change to `sim/`, `godot/` product code or the mod layer.

## Timings (full modtest set, `--max-fps 30 --audio-driver Dummy`, `PERIAPSIS_FRAME_PROF=1`, `-perf-log`)

Clock: the perf log's own timer (ms since the log opened, which is the game's start).

| | Before (run 1, `C:/tmp/p1841-r1`) | After (run 2, `C:/tmp/p1841-r2`) |
|---|---|---|
| Hub ready (`load ready`, `Starting Editor harness game`) | 91.3 s | 83.8 s |
| Longest frame before the hub | 62.5 s | 62.7 s |
| Launch pressed | never (`launch from hub` not logged) | 96.1 s |
| Flight ready (`load ready`, `Launching TweakScale harness`) | never | 97.9 s, 1.85 s after the press |
| Launch refused | yes, silently (plan 832) | no (`launchRefusal` null) |
| Harness result | no final JSON, 610 s cap | JSON written, `failures` empty, `launchedLanded` true, `launchedMassKg` 348 |
| Run wall time | 610 s (killed) | 111 s |

The brief's earlier numbers were 82.8 s ready and 60.3 s longest frame; the same scenario measured 83.8 to 91.3 s and 62.5 to 62.7 s here (the machine is shared).

## The 60 s frame

The longest frame runs from the load's start to its end (`[hub] frame 62809 ms`, running `crew-warmup` at the end). Its instrumented scopes are empty: all of it is
`rest` (the scripted run runs the load's steps at once, so the whole load is one frame). Its contents by `godot.log`:

- `Loading the game's data` 31.7 s, which is the session bootstrap (`[Periapsis] session bootstrap (ms)`, run 2): bodies 6.1 s, height and biome maps
  16.4 s (read on a thread, waited for on the main thread), site flattens 0.05 s, part catalogue and physics 0.2 s, session 8.1 s, tech tree and crew
  0.8 s; patches 3.8 s before it; body overlays 14.1 s; `remaining part data` 7.8 s inside the session create.
- `Entering the space centre` 29 s (the space centre's nodes and textures are on the main thread: body nodes 1.4 s, the rest in worker and frames).

Not fixed here. It is recorded as an open entry in `docs/plans/known-bugs.md` ("Starting a modded game freezes the main thread for about 60 s in one frame"),
with the breakdown and the function that takes the `remaining part data` step. A player under the loading screen sees the same single-call steps: the
bootstrap yields only between steps, so splitting the session bootstrap across frames is the fix, and it is a design change for the owner.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (before and after the harness change).
- Quick tier (see the hand-back for the `Passed!` count and the warning count).
- Harness: `editor-part-mods -mods-tweakscale` run 2 as in the table.

## Process notes

- A stopped scenario leaves no sign except the status line; a harness that waits for an outcome needs a fail-fast on the refusal it can read.
- The run 1 `timeout -s KILL 610` left no Godot process of this plan; other agents' Godot processes were not touched.
