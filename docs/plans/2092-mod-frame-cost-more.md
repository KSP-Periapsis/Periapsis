# 2092: mod frame cost, fourth pass (every mod on: the tick loops, the render read)

**Status:** done. The moho frame with every mod on goes from 7.13 to 5.59 ms unprofiled (22 %; three runs each, alternated). The
staging hitches are unchanged and are the largest thing left.

Continues plan 2085 (three passes). Same craft, same harness, same rule: a change is judged by the unprofiled frame time against a baseline build
run alternately; the profiler only says where to look.

## Problem

Plan 2085 left the two tick loops (`mod.phase.fixed-update-loop` 1.34 ms, `mod.phase.update-loop` 0.94 ms with the profiler on) half unexplained:
the mods' own named messages added up to about half of each loop, and "the tick loops' per-message cost outside the mods' own code" was not measured
because a lap per send costs as much as the send. The render read (`mod-renders` 0.59 ms) reported no object and still cost half a millisecond.

## Method

- A temporary full copy of the owner's modded install (58 `GameData` folders, every one but `Squad` and `SquadExpansion`, plus
  `ModuleManager.4.2.3.dll`, all named in `-mods`), the bench craft `tools/bench/restock-moho-lander-multi-vessel.craft` (70 parts, five vessels
  stacked), harness `launch` (900 frames, one physics tick a frame), `PERIAPSIS_LAUNCH_STAGE_EVERY=2`, `PERIAPSIS_HARNESS_PRESS_TOOLBAR=KerbalEngineer`,
  `PERIAPSIS_QUALITY=0`, uncapped fps, `--audio-driver Dummy`, temporary saves and settings.
- Baseline: a second worktree of `a866d3f3` (the branch point), built once, run alternately with the branch, unprofiled.
- To find the cost without a lap per send: counts instead of times. `PERIAPSIS_MOD_LAPS=1` now reports how many behaviours each loop walks
  (`mod.count.fixed-updates`, `mod.count.updates`, `mod.count.late-updates`, `mod.count.snapshot`) and a one-off list of the candidates by type (a
  temporary dump, removed) said what they are. A whole loop's lap (one per phase, not per send) then showed what each change did.
- **The end state of a run is not a check here.** The altitude after 900 ticks differs from run to run on one build: the baseline's five
  unprofiled runs ended at 1,185 to 1,202 m, the branch's five at 1,201 to 1,204 m, and the branch's profiled runs at 1,185 to 1,204 m (both builds
  land near 1,186 or near 1,202 m). The mass (634.614 kg), the part count (12), the tick count (900) and the mod exceptions (12) are the same in
  every run. So the launch with every mod on is not repeatable to the metre and cannot show that two builds behave the same; the tests below carry
  that.

## Findings

1. **1,521 of the 1,820 behaviours in each tick loop are the part catalogue's prefab parts.** With every mod on the world holds 3,239 behaviours;
   1,820 have `FixedUpdate` and 1,819 have `Update`. 1,521 of each are stand-in `Part` objects that are live and started but never active (the
   prefabs the part list is made from; a craft's own parts before they are staged are the same case). The stand-in part's two messages return at
   once for a part that is not active, so 3,042 sends a tick did nothing but the send itself: the slot lookup, the mute tests, the culture, the
   phase names and, with the profiler on, a scope each. The gates save 3,082 sends a tick (`mod.count.gated-sends`).
2. **One muted method made every send pay three set lookups.** The run has one muted message (`PQSManager.PQSWrapper.Update`, a missing field).
   From then on the muted-type set, the muted-instance set and the failure table are not empty, and every send asked all three, each with a
   (reference, string) key hashed. That was about 0.36 ms in each of the two loops (the part of each loop no named message explained, the same in
   both). A player's modded install very likely has a muted method too.
3. **Each send allocated about 37 bytes.** The allocation profile dropped from 747 to 631 KiB a frame with the gates alone (3,082 sends); which
   call inside the send allocates was not found (the culture set of an unchanged value does not, `MessageCultureTests`).
4. **The render read looked at 2,000 renderers a step to report none.** The registry holds 2,290 renderers (the parts' own models); a read filtered
   them by state (0.17 ms), then looked up the part above each and tested the 480 under a vessel's part for a replaced mesh or a mod-made object
   (0.30 ms). Nothing in this flight draws through this channel (0 records). What the filter reads changes only at the stagings: the list was scanned
   again in 5 % of the frames.
5. **The staging hitches are the part hosts made again.** A frame over 50 ms is a staging: `ext.ensure-hosts` 12 to 140 ms (the parts of the
   split-off vessel get a new vessel key, so their hosts are disposed and created again, one frame allocating 60 MB) and `np.scene-events` 9 to
   29 ms (the mods' own vessel-modified handlers). Not changed here.
6. The timing stages before and after the behaviours' `FixedUpdate` cost nothing in this run (`mod.phase.fixed-stages-early` and `-late` 0.000 ms
   and no allocation: no callback ran).

## Results

Unprofiled, every mod on, moho craft, ms per frame after warm-up (baseline and branch alternated; the first four rows are the branch with the gates
only, the last six the final code):

| Run | Frame mean | p95 | frames over 50 ms | worst frame |
|---|---|---|---|---|
| baseline 1 | 7.18 | 13.4 | 6 | 176 |
| gates only 1 | 6.51 | 12.3 | 4 | 173 |
| baseline 2 | 7.12 | 13.6 | 5 | 170 |
| gates only 2 | 6.52 | 13.1 | 6 | 174 |
| baseline 3 | 7.00 | 13.5 | 5 | 156 |
| final 1 | 5.40 | 10.3 | 5 | 164 |
| baseline 4 | 7.23 | 13.8 | 6 | 193 |
| final 2 | 5.73 | 12.6 | 5 | 169 |
| baseline 5 | 7.15 | 12.5 | 4 | 165 |
| final 3 | 5.63 | 10.4 | 6 | 155 |

Mean of the means of the last six: baseline 7.13 ms, final 5.59 ms (22 % less; 140 and 179 frames a second). The gates alone were 7.15
to 6.51 ms. The long frames are the stagings and are the same either way.

Profiled scopes (frame profiler and `PERIAPSIS_MOD_LAPS=1` on, so inflated; one run each, ms per frame; the last column is the final code, which
also has the engines mirror change):

| Scope | Before | Gates | + mute fast paths | + kept render list |
|---|---|---|---|---|
| frame mean (profiled) | 7.18 | 6.86 | not read | 5.70 |
| `session-step` | 5.30 | 4.77 | 4.19 | 4.20 |
| `ext.provider-step` | 3.74 | 3.01 | 2.42 | 2.44 |
| `np.world-tick` | 2.49 | 1.74 | 1.13 | 1.18 |
| `mod.phase.fixed-update-loop` | 1.29 | 0.90 | 0.62 | 0.65 |
| `mod.phase.update-loop` | 0.89 | 0.59 | 0.26 | 0.28 |
| `mod.phase.start-check` | 0.17 | 0.07 | 0.07 | 0.08 |
| `mod-renders` | 0.53 | 0.61 | 0.58 | 0.06 |
| `pose-nodes` (holds `mod-renders`) | 1.31 | 1.49 | 1.37 | 0.91 |
| allocation, KiB a frame | 747 | 631 | 638 | 605 |

The named messages are unchanged, as they should be (FerramAerospaceResearch FixedUpdate 0.34 and 0.37, MechJeb 0.09 and 0.10, KerbalEngineer OnGUI
0.24 and 0.27): what went is the host's own share. The fixed-update loop is now 0.65 ms against 0.54 ms of named messages.

KER only (`-mods ReStock,ReStockPlus,KerbalEngineer`, same install copy, unprofiled, alternated): baseline 3.61 and 3.58 ms, final 3.01 and
2.99 ms (17 % less; p95 7.3 and 6.7 against 5.9 and 5.9). **This run is repeatable, and both builds end in the same state:** altitude 2,044.6454 m,
speed 174.4262 m/s, vertical speed 174.3939 m/s, mass 634.614 kg and 12 parts in all four runs, no mod exception, and the 54 elements of the
readout window (kind, place, size, text) are the same in the baseline and the final build once the window's per-process id is taken out.

## Changes

- `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`
  - `IPeriapsisFrameGate`: a behaviour whose own `FixedUpdate`, `Update` and `LateUpdate` do nothing while it is idle. The tick's three phase loops
    (`SendPhase`) do not send those messages to it then. The gate holds only for the methods the gate type itself declares (a subclass with its own
    method of that name is sent it), it is read when the behaviour's turn comes (one made active earlier in the same loop is sent the message), and
    a skipped send still ends a run of failures as the send that returned did. `PERIAPSIS_MODHOST_FRAME_GATES=0` (or `FrameGatesOn = false`) sends
    everything, as before. Not kept: the diagnostic `PeriapsisLastMessage` does not name a skipped message, and the profile's
    `mod Assembly-CSharp FixedUpdate`/`Update` scopes no longer hold the idle parts.
  - "Started" is read from the behaviour (`MonoBehaviour.PeriapsisStartedIn`, the runtime that sent its `Start`), not from the set, in every loop;
    the set is still the record and is asked when another runtime's mark is on the behaviour. A copy of a behaviour starts without the mark.
  - The muted-type set is asked only for a slot some runtime muted (`MessageSlot.MaybeMuted`), the muted-instance set and the failure table only for
    a behaviour that has an entry (`PeriapsisMutedEntries`, `PeriapsisFailingEntries`, kept with the sets). The answers are the sets'.
  - A phase loop passes each candidate's message slot (made with the candidate list) instead of looking it up by type and name per send; the start
    check sets its phase name once; a send inside a pass does not set the culture the thread already has.
  - `mod.count.*` counts and laps for the fixed stages under `PERIAPSIS_MOD_LAPS=1`.
- `modhost/Stubs/Assembly-CSharp/World.cs`: the stand-in `Part` is a gate: idle when its state is not active (the first test of its two messages).
- `modhost/Stubs/UnityEngine.CoreModule/Objects.cs`, `RectTransform.cs`: the marks above on `MonoBehaviour`, cleared on a copy
  (`Object.Instantiate` copies fields); `GameObject.ModMadeVersion`.
- `modhost/Runtime/NativeModuleProvider.cs`
  - `DrawnRenderers`: the renderers a render read can report (under a part, and a line, a model object with a replaced mesh, or a mod-made object),
    kept while nothing they are found from changed (`RenderStamp`: eight counters, see below). The read (`ReadRenders`, unchanged apart from
    `PartAbove` moved into a method) runs on that list; every renderer it leaves out is one the read skipped before touching anything. With nothing
    to read and nothing recorded `RenderObjects` returns before the working-folder change. `RenderReadCache = false` scans and reads everything, as
    before. `RenderOwned` now counts only the renderers of the list.
  - The engines mirror finds a part's multi-mode module by a loop (was a query per part per vessel per step), and the guarded engine switch is its
    own method (`SwitchEngine`), so its closure is allocated only when an engine is switched (it was allocated for every module of every part).
- `modhost/Stubs/UnityEngine.CoreModule/Rendering.cs`, `Camera.cs`, `modhost/Runtime/ModelObjectVisibility.cs`: the counters the kept list needs:
  `Renderer.PeriapsisVersion` (a renderer made, dropped from the registry, switched on or off), `Mesh.PeriapsisAnyRevision` (any mesh's revision
  moved), `MeshFilter.PeriapsisMeshVersion` (a filter's mesh set or made), `ModelObjectVisibility.BuiltVersion` (a built mesh recorded).

### The kept list's rule

The list is the one a new scan gives while all of these are unchanged: `Transform.ParentVersion` (a reparent), `GameObject.ActiveVersion` (an object
switched or destroyed), `GameObject.ComponentVersion` (a component added, removed or destroyed: the renderer, its mesh filter, the part above it),
`Renderer.PeriapsisVersion`, `Mesh.PeriapsisAnyRevision`, `MeshFilter.PeriapsisMeshVersion`, `ModelObjectVisibility.BuiltVersion`,
`GameObject.ModMadeVersion`. The owners (which vessel a part belongs to) are not in it: the read tests them on every read. A mod that rewrites a mesh
every frame makes the list a scan every frame, which is what it was.

## Tried and not kept

- A cache of the head's text measures for the canvas windows (as the immediate-mode windows have): `canvas.record-total` 0.226 against 0.229 ms,
  no change, reverted. The canvas window's 0.2 ms a frame is its layout, not its text measures.

## Not done

- **The staging hitches** (4 to 6 frames over 50 ms a run, the worst 155 to 193 ms): the hosts of a split-off vessel's parts are disposed and made
  again because the host key holds the vessel key. Keeping a host across the split (a re-key in the session and a move of the stand-in part to the
  new vessel in the provider, with the events the original sends) is a behaviour change with its own plan.
- The canvas window (`np.gui.end-pass` 0.23 ms, 59 KiB a frame): one mod window is laid out again every frame. A kept layout needs a change
  counter for every property a layout reads.
- Kerbal Engineer's OnGUI (0.27 ms) and its text measures, as plan 2085 left them.
- `ext.host.save-state` (0.32 ms, 57 parts a frame) and `ext.ensure-hosts` between stagings (a key string per part per step).
- The step's per-vessel loops scan every part of every vessel (`np.v.engines` 0.12, `np.v.poses-state` 0.12 ms): a table by vessel would need the
  part list to be stable across the loop, which was not checked.
- The start check still walks all 3,239 behaviours (0.07 ms); a list of the not-yet-started ones would do.
- Where a send allocates its 37 bytes.
- Core sim scopes that grow with the split-off vessels (`pw.nearby` 0.44, `nb.step-debris` 0.36, `db.integrate` 0.30 ms).

## Tests

- `modhost/Tests/FrameGateTests.cs` (new, 10 tests): an idle behaviour is not sent its messages and an active one is in the same tick; one made
  active earlier in the loop is sent the message that tick; the work behind the gate is the same with the gates on and off; a subclass's own method
  is sent whatever the gate says; gates off sends everything; an idle tick ends a run of failures as the returned send did; a part calls its modules
  only while active, the same with gates on and off; a copy of a started behaviour gets its own start; a behaviour is started once and a destroyed
  one is sent nothing; a tick over 500 idle behaviours allocates nothing for them.
- `modhost/Tests/ModExceptionCapTests.cs`: a call that returns ends a run of failures (no mute after two short runs); a copy of a muted instance
  is called. The existing mute tests cover the muted type and instance paths.
- `modhost/Tests/RenderReadCacheTests.cs`: `A_read_from_the_kept_list_gives_the_same_records_as_a_scan_of_every_renderer`: two providers, one with
  the kept list and one scanning, through 19 steps that each change one thing the list is made from (a new object, a renderer or an object switched,
  a mesh replaced or rewritten in place, a reparent, the mod-made flag, a renderer, an object and the part destroyed, a line added); three steps with
  no such change must keep the list.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines. Data 1,391 passed; ModHost.Native 567 passed,
  8 skipped; Sim 6,248 passed, 1 skipped; 0 failed.
- The mod host's tests with the install copy as the mod corpus (`PERIAPSIS_MOD_CORPUS`), by class name: `Firespitter`, `FarFlight`, `FarChute`,
  `FlightComputerMods`, `ModAutopilot`, `KerbalEngineer`, `Render`, `B9PartSwitch`, `DMagicFromDll`: 60 of 60 passed; `MechJeb`, `Kas`, `Kis`, `TweakScale`, `ProceduralParts`,
  `SystemHeat`, `NearFuture`, `Scan`, `SmokeScreen`, `Restock`, `DeployableEngines`, `KerbalActuators`: 83 of 83 passed. The whole project with the
  corpus set did not finish inside ten minutes in one command and was not run to the end, so the other corpus-backed classes were not run.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Harness: `launch` as in Method; the KER-only pair for the end state.
