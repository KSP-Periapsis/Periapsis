# Plan 2008: a mod load order (stock, bundled, external; external arranged by the player)

**Status:** plan written, waiting for approval. No code changed.

## Goal

Owner, 2026-11-24: a mod load order, as many games have. The stock game first, then our own bundled mods (`mods/`, e.g.
`mods/AlarmClock`), then the external mods. The external mods' order can be arranged by the player on the mods page. First
default rule: Ferram Aerospace Research (FAR) loads last among the external mods. Behind it: the intermittent FAR
`LoadGlobals` "Collection was modified" (known-bugs, plan 2006), which plan 2007 (shelved) tried to fix by publishing the
flight-state object later.

## Where the order comes from today (investigation)

| Stage | File | Order today |
|---|---|---|
| Enabled external set | `data/Content/ModSet.cs` | A `SortedSet` (ordinal, ignore case). `Folders` is name order; the set has no order of its own. Saved as `EnabledMods` (comma list) in the Godot head section of the settings file (`data/Settings/EnabledModsSettings.cs`), and per game in `mods.txt` |
| Choice at start | `data/Content/ModSelectionSource.cs`, `godot/Scripts/Boot/BootFlow.Mods.cs` (`ApplyModsArgument`) | `-mods`, else `PERIAPSIS_MODHOST_NATIVE_MODS`, else the saved set; `ModSelection.Loaded` is a `ModSet`, so name order again |
| Folders the native host loads | `modhost/Runtime/NativeModuleProvider.cs` (`ResolveFolders`, `InstallIfEnabled`) | Keeps the order it is given. From the head that is `ModSet.Folders` (name order); from `PERIAPSIS_MODHOST_NATIVE_MODS` it is the variable's order |
| DLL load | `modhost/Runtime/NativeModLoader.cs` (`Load`, `PluginDlls`) | Folder by folder in the given order, DLLs within a folder by path. Libraries resolve lazily through `NativeModLoadContext`, so a dependent before its library still binds. Held back: stand-in names, missing dependencies (`MissingDependencies`), same-name duplicates (`ChooseCopies`) |
| Type registration, `[KSPAddon]` list | `NativeModLoader.Register` -> `_addons` | Assembly order (from the DLL order), types in `GetTypes` order |
| Addon creation (Awake) | `NativeModLoader.StartAddons`; called in `NativeModuleProvider.EnsureWorld` (Instantly, then MainMenu), `EnterScene`, `PSystemSpawn` | `_addons` order. All "instantly" addons of all mods are made in one pass, then `EngineRuntime.StartNow` starts them all |
| Loading frames | `NativeModuleProvider.RunLoadingFrames` | Whole ticks (every live behaviour, every coroutine) until 25 quiet frames: no pending routine and `BusyWorkers()` not above the baseline. One shared window for every mod |
| `ModuleManagerPostLoad` hooks | `NativeModuleProvider.RunPostLoadHooks` | Static form: assembly order. Instance form: `world.Runtime.Objects` order. All hooks, then one more shared `RunLoadingFrames` |
| Start/Update/coroutines | `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs` (`RunTick`, `StartCoroutine`, `Advance`) | Behaviour creation order. `StartCoroutine` steps the body to its first yield on the calling thread at once; later steps run in `_routines` order on whatever thread calls `Tick` |
| Part module registration | `NativeModLoader.Register` (`_modules`, by class name) | A dictionary; a later assembly's class of the same name overwrites (first/last is by assembly order) |
| Config read | `data/Content/ConfigDatabase.cs` (`TopFolders`: name order), `ModSet.Includes` | Path order |
| Patch passes | `data/Patch/Dialect/PatchApplier.cs` (`StageGroup`/`StageMod`/`StageSub`) | `:FIRST`, unmarked, then `:BEFORE`/`:FOR`/`:AFTER` grouped by the named mod (ordinal), `:LAST[mod]`, `:FINAL`; within a stage file index then statement order. `:NEEDS` gates |
| Bundled mods | `data/Mods/ModPlugins.cs` | `SortedDictionary` of assemblies by name, types by full name. Fixed, not player-visible. `DisabledBundledMods` key switches one off |
| Mods page | `godot/Scripts/Boot/ModListPanel.cs`, `StartMenu.cs` | One check box per installed folder, name order, select-all/none glyph buttons |

## What the original does, and what the player order may govern

The original's plugin loader loads the DLLs of `GameData` in path order (folder names alphabetical) and lets a plugin
declare it must come after another (`KSPAssemblyDependency`), which moves dependents after their dependencies `[P]` (public
modding documentation; no decompiled source read). Addons are created in assembly order. The patcher's pass order is its
published documentation and every patch author writes against it. The original has no player-arranged order: that part is
an owner design choice beyond the original, recorded as such.

Governed by the player order (external mods only):

- the order of the folders handed to the native host, so DLL load, registration, addon creation (each startup kind),
  `ModuleManagerPostLoad` calls, and from those the order of `Start`, `Update` and coroutines;
- the per-mod load barrier below (one mod's load work finishes before the next mod's starts).

Fixed (never player-arranged):

- stock first, bundled second (in id order), external third. The bundled mods are in-process `IPeriapsisMod`s with no addons
  or coroutines of the native kind; their relative order is ours and stays fixed;
- dependencies: a DLL that references another mod's assembly (`MissingDependencies` already reads the references) loads
  after it whatever the player says. The resolver moves the dependency up (or the dependent down) and the mods page shows
  the row as held by a dependency (icon + tooltip naming it). Libraries (`000_Harmony`, `ModuleManager.*.dll` at the
  `GameData` root, the `PresentNotStartedAssemblies`) are referenced by others and so come first by this rule, as their
  `000_` names make them come first in the original;
- the patch passes and `:NEEDS` (mods rely on them; changing the pass order by player order would break patch sets that
  were written against the documented one). Config file read order stays path order;
- part module name resolution: unchanged (a duplicate class name across mods is reported, not resolved by order).

## Design

### Order data (core: `data/`)

- `data/Content/ModLoadOrder.cs` (new, pure): `ModLoadOrder.Resolve(installed, saved, defaults, dependencies)` returns the
  full ordered list of external folders. Steps: (1) the saved order, dropping folders no longer installed; (2) installed
  folders missing from it (new mods) inserted by the default rules, else in name order after the last saved folder that
  precedes them by name, else at the end; (3) default "last" rules applied only to folders the player has never placed
  (see below); (4) a stable topological pass for dependencies (a dependent is moved after its dependency, everything else
  keeps its relative order). Disabled mods keep their place in the order (ticking one on again puts it back where it was).
- `data/Content/ModLoadOrderDefaults.cs` + an embedded data file `data/Mods/mod-load-order-defaults.txt` (one rule per
  line: `last <folder-or-assembly-name>`, `first <...>`, `#` comments). First rule: `last FerramAerospaceResearch`. A rule
  matches a folder by its name or by the assembly name of a DLL it holds (the head passes the names it read), so a renamed
  folder still matches. No mod name in code.
- "Never placed" is recorded: the saved order is written only after the player moves a row (or presses reset). Until then
  the order is computed fresh each start from the defaults, so a newly installed FAR lands last. Once the player has moved
  rows, a newly installed FAR still goes last (rule applied to new folders), but FAR the player moved stays where they put it.
- `data/Settings/ModLoadOrderSettings.cs` (new): key `ModLoadOrder` in the Godot head section beside `EnabledMods`, the
  comma-joined folder list. No key: no player order (defaults only).
- `ModSet` stays a set (the per-game `mods.txt` comparison is about which mods, not their order). The ordered list is
  `ModSelection.LoadOrder` (new, `IReadOnlyList<string>`), set at start beside `ModSelection.Loaded`: the resolved order
  restricted to the loaded set. `-mods` and `PERIAPSIS_MODHOST_NATIVE_MODS` choose the set; the order still comes from the
  resolver (the variable's own order is no longer the load order, which the harness lists did not rely on; say so in the
  README).

### Mods page (Godot head)

- `ModListPanel` rows: the check box, then two `UiKit.GlyphButton`s drawn with `UiKit.DrawArrow` (up/down) with tooltips
  (`#PERI_menu_mods_move_up_tip`, `..._down_tip`), and in the bar a reset glyph (`#PERI_menu_mods_order_reset_tip`) that
  removes the saved order. A row held by a dependency or a default rule shows a small lock/info glyph with a tooltip naming
  the reason ("loads after X, which it needs"; "loads last by default"). No new text buttons. Order is the list's order; the
  stock line stays above, and a line "Bundled: Alarm clock" (the bundled mods, in their fixed order) sits between stock and
  the external list, so the three tiers are visible.
- A change writes `ModLoadOrder` at once. Mods load once per process, so an order change takes effect on the next start;
  the existing restart question (`ModChoiceDialog`, used for enable changes) is offered for an order change too.
- Localised strings: the seven languages of the UI string table.

### Native host (experimental branch only)

1. `NativeModuleProvider.InstallIfEnabled` / the head pass `ModSelection.LoadOrder` (not `ModSet.Folders`). `NativeModLoader.Load`
   already follows the folder order; add a dependency-stable sort of the DLL list (the same rule as the resolver, on assembly
   references) so a direct `PERIAPSIS_MODHOST_NATIVE_MODS` run also never loads a dependent before its library.
2. `NativeModLoader` records each assembly's folder (`ModOf(Assembly)`), and `StartAddons` gains an overload for one mod's
   assemblies.
3. **Per-mod load barrier** in `EnsureWorld` (the race fix, see the assessment): instead of "all Instantly addons, one loading
   window, all post-load hooks, one window", run for each mod in order: its Instantly addons, `StartNow`, then loading frames
   until that mod is quiet; then for each mod in order: its `ModuleManagerPostLoad` (static and instance), then frames until
   that mod is quiet. "Quiet" for a mod = no outstanding tracked task of that mod (below) and none of its routines runnable
   for 25 frames; a routine waiting on a condition that only a later scene makes true (`WaitWhile`/`WaitUntil` not yet satisfied)
   does not hold the barrier (cap: 1,500 frames per mod, as now, and logged when hit).
4. **Mod task tracking.** A mod's hook and Instantly-addon creation run with `TaskScheduler.Current` set to a host
   `ModWorkScheduler` (one per mod; it queues to the thread pool and counts outstanding tasks). `TaskFactory.StartNew` without an
   explicit scheduler, and continuations, inherit `TaskScheduler.Current`, so tasks a mod starts from its load code are counted
   under that mod. `Task.Run` uses the default scheduler and is not counted; it keeps the current `BusyWorkers` fallback. Whether
   FAR's `ConfigAdapter` uses `TaskFactory.StartNew` with default options is to be checked by IL metadata (`modil`) in slice 5
   `[H]` until then (plan 2006 names `TaskFactory.StartNew`).
5. **Hold a mod's coroutines while its own tasks run.** While a mod has outstanding tracked tasks, `EngineRuntime.Advance` does not
   step routines whose owner belongs to that mod (`Update`/`LateUpdate` still run, so a mod that picks results up from an Update
   still progresses; plan 1648 measured FAR doing that). This is what closes the 2006 window: `LoadGlobals` (owner: FAR's object)
   cannot resume while FAR's reload Task clears and refills `AtmosphericData`. The original has one main thread and, there,
   `LoadGlobals` waits for the flight-state object, which only appears scenes later, long after the reload `[P]`.
6. FAR last comes from the default rule; nothing names FAR in host code.

## Race assessment (plan 2006)

Loading FAR last does **not** by itself remove the race. Plan 2006 found that the only collection with a second writer is
`FARAeroData.AtmosphericData`, and both its writer and its reader are FAR's own code: the post-load reload
(`ConfigAdapter.LoadConfigs` on a pool `Task`, started from FAR's `ModuleManagerPostLoad`: `BeforeLoaded` clears it, `Load` fills
it) against FAR's main-thread coroutine `LoadGlobals`. No other mod writes it, and the one host-served list it reads
(`FlightGlobals.Bodies`) was written only on the bootstrap thread in four traced runs. Putting FAR last changes when FAR's hook
runs relative to other mods, but the overlap is between FAR's own Task and FAR's own coroutine, inside one shared loading window.
(The brief's "other code changes a list FAR is enumerating" is corrected here: plan 2006's most likely writer is FAR itself.)

What closes it is items 3 to 5: FAR's post-load hook runs in its own barrier, its reload Task is tracked, and FAR's coroutines do
not step until that Task chain has finished. FAR last then has a real effect too: the barrier after FAR's hook is the last load
step, so no later mod's load work shares frames with FAR's reload, and everything FAR reads at load (other mods' settings, the
patched database, every other mod's addons) is complete. Plan 2007's failure mode (FAR flight code before `LoadGlobals` finished)
cannot occur, because nothing is published later; `LoadGlobals` simply completes inside the barrier.

**Slice 5, IL check (`modil --refs Task` on `FerramAerospaceResearch.dll` and `.Base.dll`; metadata only, no decompiled source).**
`ConfigAdapter`'s `DoLoadConfig`, `DoSetup` and `SaveAll` each start their task with `Task.Factory.StartNew(Action)`: the one-argument
overload, no options and no scheduler (`call Task::get_Factory; ldnull; ldftn ...; newobj Action; callvirt TaskFactory::StartNew`). Its
scheduler is therefore `TaskScheduler.Current` at the call, which is the mod's `ModWorkScheduler` when the call runs under the barrier. The
assembly has no `Task.Run`, `HideScheduler` or `TaskScheduler.Default` use on those paths, so the tracker sees the reload. `FARAddonLoader`'s
`DoLoad` starts `InitTask` the same way (the addon scan, `Base.dll`). The `Parallel.For` in `HeatmapsGUI` is an editor sweep, not load work.
`DoLoadConfig` starts its task inside a coroutine's step; a coroutine step under the barrier runs under its owner's scheduler
(`EngineRuntime.StepBody`), so that start is counted too. Not tracked: `Task.Run` (the existing busy-worker check still covers it).
The thread trace the brief asked for in slice 5 was not run: slice 6 was changed by the owner to force the race without tracing, and
its counts are the evidence (see Outcome).

## Core vs native-host

- Core (to `main` and to `experimental-native-modssupport`): `ModLoadOrder`, `ModLoadOrderDefaults` + data file,
  `ModLoadOrderSettings`, `ModSelection.LoadOrder`, the mods page (reorder glyphs, tiers line, reset, restart question),
  strings, data tests, the harness `ModListCheck` additions. On `main` the order is stored and shown but loads nothing
  differently (no native host there); bundled-first is already true on both.
- Native host only (`experimental-native-modssupport`): passing the order to `NativeModuleProvider`, the dependency-stable DLL sort,
  per-mod addon start, the load barrier, `ModWorkScheduler`, the coroutine hold, FAR tests and the repeated-launch check.

## Tests

Quick tier (no trait, under 200 ms each):

- `tests/Periapsis.Data.Tests/ModLoadOrderTests.cs`: saved order kept; removed folder dropped; new folder placed by name; `last`
  rule puts a never-placed FAR at the end; a moved FAR stays where moved; a newly installed FAR goes last after the player placed
  others; dependency moves a dependent after its library and keeps the rest stable; disabled mods keep their place; a rule matches
  by assembly name when the folder is renamed.
- `tests/Periapsis.Data.Tests/ModLoadOrderSettingsTests.cs`: read/write round trip, no key = none, empty list.
- `modhost/Tests/ModLoadBarrierTests.cs` (host, no install): a fake mod behaviour whose hook starts `TaskFactory.StartNew` that
  clears and refills a list over several ms, and a coroutine owned by the same behaviour that enumerates the list each frame: with
  the barrier, 0 exceptions in 50 repetitions; with the hold disabled (a test switch), the race reproduces at least once (the
  negative control). A second test: two fake mods, the second's Instantly addon is not created before the first's tracked task ends.
- `modhost/Tests/NativeModLoaderOrderTests.cs`: `Load` with folders `[B, A]` registers B's addons first; a dependent listed before
  its library is loaded after it.

Install / corpus tier:

- `modhost/Tests/FerramAerospaceFromDllTests` (existing class, new test): with the standard list in name order passed through the
  resolver, `Loader.Assemblies` ends with FAR's assemblies, and the post-load hook log shows FAR's hook last.
- Harness `-harness mod-list` (`godot/Scripts/Harness/Boot/ModListCheck.cs`, new `-modorder` option): press FAR's up arrow twice,
  check the saved `ModLoadOrder`, restart, check the new process logs that order (`Mods loaded:` line gains the order), press
  reset, check the key is gone and FAR is last again; screenshot the page.
- Repeated-launch check: `-harness launch` with the standard list (`modhost/README.md`), 10 runs on the branch, each with its own
  fresh `-saves`/`-out`, counting `Collection was modified` lines in each `godot.log`; report N of 10. With the hold disabled
  (`PERIAPSIS_MOD_LOAD_BARRIER=0`), the same 10 runs are the baseline (plan 2006 saw 1 in about 5). Pass: 0 of 10 with the barrier,
  and every run's ascent passes.
- Load time: the barrier serialises the load; report the loading-frames wall time for the standard list before and after
  (`profileTotalMs` of the launch run). Pass: under 10 % slower or the owner accepts the number.

## Open questions for the owner

1. Order changes take effect on the next start (as enable changes do). Offer the restart question at once, or only when leaving
   the mods page? (Default: the same question as an enable change.)
2. Should the player be able to override a dependency (put a mod before its library)? Default: no; the row shows why.
3. Per-game order: a game's `mods.txt` stores which mods, not their order. Default: the order is global (one per install), not per
   game.

## Not in scope

The patch pass order, config read order, part-module name clashes, the bundled mods' relative order.

## Outcome (slices 1 to 5 done; slice 6 partly done)

**Done.** Mod order (slices 1 to 4) and the native-host barrier (slice 5): `ModLoadBarrier` (the frames loop, the quiet rule),
`ModWorkScheduler` (per-mod task scheduler, `PERIAPSIS_MOD_TASK_DELAY_MS` test knob), `EngineRuntime.RunUnder` /
`PeriapsisSchedulerOf` / `PeriapsisHoldRoutine` (messages and coroutine steps run under the owner's mod scheduler; a coroutine holds
while its mod has tasks outstanding; `WaitUntil`/`WaitWhile` waits do not hold the barrier), `StartModsOneByOne` (loading addons,
`StartNow`, frames, then post-load hooks, frames, per mod in folder order). `PERIAPSIS_MOD_LOAD_BARRIER=0` is the single pass, which
keeps the per-mod task tracking so the knob reaches it (no barrier, no hold).

**Slice 4 leftovers, done:** `Ferram_aerospace_loads_last_in_the_default_load_order` (corpus test: `OrderFolders` puts FAR last;
`NativeModLoader.Load` in that order ends with a FAR assembly), and the `modhost/README.md` paragraph (the variable names the set,
the resolver orders it).

**Slice 3 harness, `-harness modlist -modorder`:** first run failed for a harness reason and was fixed in the head: with no install
known yet (a fresh `-content-settings` file, written by the check after the boot reads it), `LoadOrderOf` ordered nothing, so
`ModSelection.LoadOrder` was empty. It now orders the loaded set when no install is known (`BootFlow.Mods.cs`). Run with
`-mods ModAlpha,ModBeta,ModGamma`: passed (`loadOrder` ModAlpha,ModBeta,ModGamma; saved order ModBeta,ModAlpha,ModGamma; reset
drops the key). Screenshot `modlist-order.png` (in the run folder `C:\tmp\p2008-runs\modorder4\out`, removed with the run folder):
the three tiers show (stock line, "Bundled: Alarm clock", the three external rows in the moved order), each row has up/down
glyphs, the reset glyph sits top right, and "Restart with these mods" is offered for the changed order. Observation: the first
row's disabled up arrow is hard to tell from the enabled ones at this size; not changed here.

**Barrier tests (quick tier, modhost, no install):** `ModLoadBarrierTests`: a task's scheduler is current and it is counted;
an exception in the action is rethrown; a second mod does not start before the first mod's tracked task ends (all pass). The
race itself, on fake mods (`With_the_barrier...`, `Without_the_barrier...`, 50 repetitions): the control (no barrier, the writer
delayed 10 ms) threw in the first run of five; with the barrier 0 in every repetition (these are tagged `Slow`).

**Slice 6, forced race in the real launch: not reproduced.** Harness: `-harness launch`, the standard list in
`PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods`, `PERIAPSIS_MODHOST_NATIVE=1`, install `KSP-modtest` (read only; the mod overlay copies
the mods' writes), `--max-fps 30 --audio-driver Dummy`, a fresh run folder per launch. One launch took about 6 minutes of wall time.

| Setting | Launches | `Collection was modified` lines | Ascent |
|---|---|---|---|
| barrier off, delay 10 ms (knob inert in the first build: the old path had no scheduler) | 1 | 0 | harness JSON written; pass flag not read |
| barrier off, delay 50 ms (knob inert in the first build) | 1 | 0 | JSON written |
| barrier off, delay 50 ms (control now under task tracking, knob live) | 1 | 0 | JSON written |
| barrier on, any delay | 0 | not run | not run |

The sweep stopped at three launches. Each launch costs about 6 minutes; the requested sweep (about 40 launches and 10 with the barrier on)
was more than the time it was given, and no delay had yet made the control throw, so the barrier count would not decide anything.
No delay in the runs made the control throw, so the rule in the brief keeps the FAR known-bugs entry: **not deleted**. The race stays
open as a hypothesis (plan 2006's evidence: about one launch in five before this plan).

**Load time (delay 0, `-harness launch`, standard list, `PERIAPSIS_MOD_LOG=info`; the line `mods loaded in N ms` is logged by `EnsureWorld` from the provider's own clock):**

| Setting | Run 1 | Run 2 | Mean | Altitude at 30 s (m), run 1 / run 2 | Vertical speed (m/s), run 1 / run 2 |
|---|---|---|---|---|---|
| barrier on | 30,018 ms | 30,364 ms | 30,191 ms | 4029.2516 / 4029.2516 | 279.4668 / 279.4668 |
| barrier off (`PERIAPSIS_MOD_LOAD_BARRIER=0`) | 30,488 ms | 31,233 ms | 30,860 ms | 4029.2584 / 4029.2516 | 279.4670 / 279.4668 |

The barrier adds no time: the mean is 2.2 % less with it on (the pairs differ by 1.5 % and 2.8 %, a spread of the same order as the
runs' own). The ascent matches in every run (altitudes agree to 0.007 m). The quiet rule is now one frame with no tracked task and no
runnable coroutine (it was 25 frames; the coordinator's estimate for those frames was about 30 s over 58 mods, which these runs do not
show). The 1,500-frame cap is kept and was not reached (no cap line in any run). No `Collection was modified` line in any of the four
runs. The loading takes about 30 s either way, so the time is in the loading itself, not in the barrier.

**Warnings:** `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`:
0 warnings. **Tests:** the quick tier on `Periapsis.sln`: three `Passed!` lines (ModHost.Native 426 passed, 7 skipped; Data 1371;
Sim 6210 passed, 1 skipped). FAR corpus test (`PERIAPSIS_MOD_CORPUS` = KSP-modtest) and the FAR/loader-order/barrier classes: 25 passed.

**Open:** the forced race (no delay found yet, see the table); barrier-on counts over 10 launches (2 barrier-on launches so far, neither with
the error); the thread trace
the brief planned for slice 5 (not run, since slice 6 was changed to forced runs without tracing).
