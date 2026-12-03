# Plan 2076: the editor's gizmo drag with mods (the unattributed 40 ms)

**Status:** partly done. One core fix is measured (the centre of mass and lift path of a drag frame). The stock drag comparison is **not
conclusive** (the machine was shared with other agents' Godot runs during the after runs). The mod host's own per-frame costs are measured and
named, not changed. Acceptance is not fully met; see "Acceptance".

Continues plan 2075 (`docs/plans/2075-moho-lander-perf.md`).

## Setup

- Craft `moho lander.craft` (owner's, not committed): 70 parts with mods, 59 without.
- Gizmo phase: `-harness editor-perf` `gizmoDrag` (240 frames, a `miniLandingLeg` 3x group, the Move gizmo's red arrow).
- Mods: the standard list (`modhost/README.md`), `PERIAPSIS_MODHOST_NATIVE=1`, install `KSP-modtest`. Stock: install `Kerbal Space Program`.
- Runs: `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_QUALITY=0`, `-harness-stall 400`, `--audio-driver Dummy`, uncapped fps, background mode.
- Before = commits `21237cbf` + `65880266` (profiling, no fix). After = the same plus the part-resource memo (`EditorPartResources.Of`).
  Same build procedure, runs alternated before and after, twice each.

## Harness fix (needed for any measurement)

The gizmo phase read `Editor.Gizmo.Dragging` straight after the queued press, so the flag was always false, and in the mods run the press
did not start a drag at all (a mod's control or window held the grab point; `mod.supply-editor-craft` was absent). Fixed: the state is read
after a 0.2 s wait, and when the press did not start the drag, `Editor.Gizmo.BeginDrag(false, 0, grab)` begins it (recorded as
`gizmoDragForced`). With that, the modded drag runs the supply (`mod.supply-editor-craft`, 2.5 to 4.8 ms a frame) and the mean is
about the 74 ms the plan 2075 table gave.

## The per-mod scope that read thousands of ms a frame (mod host)

`mod.gameobjects`, `mod.behaviours`, `mod.routines`, `mod.destroy-queue`, `gui.send.*`, `canvas.objects` and `canvas.roots` are **counts**, but
they went to the millisecond sink (`PeriapsisScopeSink`), so the profiler added them to the frame's time (6,429 "ms" a frame). They now go to
`PeriapsisCountSink` (calls per frame, zero milliseconds) and the harness reports them as `countsPerFrame`. Per frame: about 3,300 game objects
and 1,000 behaviours at idle, about 6,800 and 2,900 during the modded drag (the count grows during a drag; cause not found, see Remaining).

## Where the drag frame goes (ms per frame, `gizmoDrag`, mods)

Before (`B-mod1`, `B-mod2`) and after the memo (`A-mod1`, `A-mod2`). Wall mean in ms.

| Measure | B-mod1 | B-mod2 | A-mod1 | A-mod2 |
|---|---|---|---|---|
| Wall mean | 60.5 | 57.2 | 46.2 | 66.7 |
| Wall median | 58.3 | 55.6 | 45.1 | 64.3 |
| `ed.draft-changed` | 17.5 | 16.5 | 5.5 | 7.9 |
| `ed.draft-centres` | 16.9 | 15.9 | 4.8 | 7.1 |
| `ed.centres-compute` | 13.0 | 12.1 | (under top scopes) | (under top scopes) |
| `cen.masses` (`ComputePartMasses`) | 12.2 | 11.3 | (gone) | (gone) |
| `ed.centres-nozzle` | (under top scopes) | (under top scopes) | 3.3 | 5.0 |
| `ed.gizmo-move` | 26.0 | 24.8 | 13.7 | 19.0 |
| `ed.gizmo-poses` | 8.1 | 8.0 | 7.8 | 10.6 |
| `mod KerbalEngineer OnGUI` | 7.8 | 7.5 | 8.0 | 12.3 |
| `ext.scene-step` | 9.7 | 8.7 | 8.6 | 12.7 |
| `gui.layer-process` | 6.3 | 6.1 | 6.2 | 8.7 |
| `np.scene-gui` | 4.4 | 4.2 | 4.2 | 6.4 |
| `mod.supply-editor-craft` | (not in top) | (not in top) | 2.5 | 4.8 |
| GC pause per frame (ms) | 4.9 | 5.0 | 4.7 | 6.9 |

The scope rows are the reliable ones: the centre path (`ed.draft-changed` and `cen.masses`) fell by about 10 ms a frame in both after runs,
while the other top scopes moved with the machine's load. The wall mean does not separate the runs: after-run 2 was slower than before-run 1
on wall time, and its own mod scopes were 30 to 50 percent higher (`KerbalEngineer OnGUI` 12.3 against 7.5 to 8.0). The wall numbers are
noisy by at least 10 ms here.

## Stock drag (no mods)

| Run | Wall mean | Wall median |
|---|---|---|
| Before, `B-stock1` | 12.4 | 12.5 |
| Before, `B-stock2` | 13.9 | 13.6 |
| After, `A-stock1` | 18.3 | 16.7 |
| After, `A-stock2` | 19.4 | 18.1 |

**The stock drag is slower in the after runs, and this is not resolved.** The unchanged scopes of those runs (`cen.snapshot`, `ed.status`,
`ed.gizmo-move`) rose by 1.4 to 1.9 times in the same runs, and other agents' Godot processes were running during them (started 08:31 and
08:39). So the rise is most likely load. It is not shown to be load, though, and the acceptance "the stock drag is not slower" is therefore
**not demonstrated**. The memo itself removes work (a dictionary lookup per part replaces a config parse and a mod call), so it cannot account
for the rise on its own. Rerun the stock pair on a quiet machine before merging.

Also: the old `RefreshPoses` change (skip writing unchanged holder transforms) was tried and reverted. Its `ed.gizmo-poses` did not fall (8.1
before, 7.8 and 10.6 after with it), so it was not kept.

## Core fix kept

`sim/Craft/EditorPartResources.cs`: `Of(definition, kept)` is memoised per definition in a `ConditionalWeakTable`, keyed by the definition
and the kept craft modules' list object. A drag frame asks for every placed part's resources (the centre of mass, the stage readout); each
ask re-parsed the RESOURCE nodes and called `ExternalModules.PartScale`. Output is the same list, so the callers are unchanged. The cache
holds for the session: if a mod's scale for the same definition and kept list could change, the cache would hold the old answer. No such
change was found in the tests (quick tier and the targeted tests below all pass).

## Commits

| Commit | Scope | Classification |
|---|---|---|
| `21237cbf` | Head and sim profiling scopes; the gizmo phase's forced drag and `countsPerFrame` in the harness | core (for main), no behaviour change |
| `65880266` | `PeriapsisCountSink` for counts; the scene step's `np.scene-*` scopes | mod host only (branch only), no behaviour change |
| (this) | `EditorPartResources.Of` memo; this doc | core (for main) |

## Not changed (named, measured)

1. `mod KerbalEngineer OnGUI` (7.5 to 12 ms), `ext.scene-step` (the mods' `Update`s, 8.6 to 12.7 ms), `gui.layer-process` (6 to 9 ms):
   the mods' own work, run every frame, by the rule not to throttle the mods' Update or OnGUI rate. Not changed.
2. `mod.supply-editor-craft` (2.5 to 4.8 ms a frame, about 10 ms per supply every 0.5 s): the host's stand-in rebuild and the mods'
   `onEditorShipModified` handlers. Not changed.
3. `ed.gizmo-poses` (about 8 ms): `RefreshPoses` runs `LowestPoint` (every placed mesh's global transform), `PlaceFloor` and `UnfoldClamps`
   each frame. The write skip did not help; the cost is in the bounds, not the writes. A cache of the lowest point per moved holder would be
   the next step.
4. The mod world's live object count rises during a drag (about 3,300 to 6,800 a frame) and is not explained. Next: count `_objects` per
   supply, and check whether a stand-in is rebuilt on each supply.
5. GC: about 200 gen0 collections over 240 frames of the drag, 5 ms a frame of pauses with mods.

## Acceptance

- Modded gizmo drag measurably faster: **partly**. The centre path fell about 10 ms a frame in both after runs (scope level); the wall mean
  did not separate the pairs under load.
- Stock drag not slower: **not shown** (see "Stock drag").
- Nothing visible changes: the memo returns the same list; no drawn output changed in the tests.
- Quick tier: `Passed!` three times, 0 failed (ModHost native 539 passed, 8 skipped; Data 1391; Sim 6235 passed, 1 skipped).
- Targeted: Sim, 98 passed (editor stage, mass, centres, launch settings, fuel lines, staging, pad TWR); ModHost native with the mod corpus,
  27 passed (EditorShip, ModSetEditor, TweakScale).
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Commits: separate core and mod host commits (above). Nothing pushed.
