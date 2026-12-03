# Plan 2008 task doc: mod load order

Read `docs/plans/2008-mod-load-order.md` first. Each slice is one agent's work in its own worktree, with its tests. Every new
source file starts with the licence header (AGENTS.md). Name files by topic, never by plan number. No new build warnings. Run the
quick tier plus the slice's targeted tests and report which.

## Slice 1 (core, data): the resolver and the defaults

- New `data/Content/ModLoadOrder.cs`: `public static IReadOnlyList<string> Resolve(IReadOnlyList<string> installed,
  IReadOnlyList<string>? saved, ModLoadOrderDefaults defaults, IReadOnlyDictionary<string, IReadOnlyList<string>> dependsOn,
  IReadOnlyDictionary<string, IReadOnlyList<string>>? assemblyNames = null)` and `IReadOnlyList<(string Folder, string Reason)> Held`
  (rows moved by a dependency or a rule, for the UI). Steps exactly as the plan's "Order data" section. Folder names compare ordinal
  ignore case. Stock folders (`ModFolderReport.IsStockFolder`) never appear.
- New `data/Content/ModLoadOrderDefaults.cs`: parses the rule text (`first <name>`, `last <name>`, `#` comments, blank lines);
  `Default` loads the embedded resource `data/Mods/mod-load-order-defaults.txt` (add `<EmbeddedResource>` to `data/*.csproj`).
- New `data/Mods/mod-load-order-defaults.txt`: a comment saying what the file is, then `last FerramAerospaceResearch`.
- Tests: `tests/Periapsis.Data.Tests/ModLoadOrderTests.cs`, every case listed under "Quick tier" in the plan (resolver cases).
- Done when: the tests pass, quick tier passes.

## Slice 2 (core, data): storing it and carrying it through the start

- New `data/Settings/ModLoadOrderSettings.cs`: key `ModLoadOrder` in `GodotGraphicsSettings.HeadName`'s section; `Read` (null when no
  key), `Write(file, IReadOnlyList<string>)`, `Clear(file)`. Mirror `EnabledModsSettings`.
- `data/Content/ModSet.cs` (`ModSelection`): add `public static IReadOnlyList<string> LoadOrder { get; set; }` (empty by default),
  with a doc comment: the loaded set's folders in load order.
- `godot/Scripts/Boot/BootFlow.Mods.cs` (`ApplyModsArgument`): after `ModSelection.Loaded` is set, compute
  `ModSelection.LoadOrder = ModLoadOrder.Resolve(installed folders, ModLoadOrderSettings.Read(settings), ModLoadOrderDefaults.Default,
  dependencies).Where(loaded.Includes)`. Dependencies: an empty map in this slice (slice 4 fills it from DLL metadata on the native
  branch; on main it stays empty). `RecordLoadedMods` logs the order too: `Mods loaded: <set> in order <a, b, c> (from ...)`.
- Tests: `tests/Periapsis.Data.Tests/ModLoadOrderSettingsTests.cs` (round trip, no key, clear).
- Build `godot/Periapsis.Godot.csproj`. Done when: tests pass, both builds 0 warnings.

## Slice 3 (core, Godot): the mods page

- `godot/Scripts/Boot/ModListPanel.cs`: `Show` takes the ordered folder list (from the resolver) and builds one row per mod: an
  `HBoxContainer` with the existing `CheckBox`, then `UiKit.GlyphButton("ModUp_" + folder, Txt.Get("#PERI_menu_mods_move_up_tip"), ...,
  UiKit.DrawArrow up)` and the down twin; the first row's up and the last row's down are disabled. A held row (`ModLoadOrder.Held`)
  shows an info glyph whose tooltip is the reason. The bar gets a reset glyph (`#PERI_menu_mods_order_reset_tip`). Raise a new event
  `OrderChanged(IReadOnlyList<string>)`; `Order` property returns the current list. Harness accessors: `UpButton(folder)`,
  `DownButton(folder)`, `ResetOrderButton`.
- Between the stock line and the list add a caption line listing the bundled mods (`ModPlugins.Installed` names, fixed order).
- `StartMenu.cs` / `BootFlow.cs`: on `OrderChanged`, `_settings.Update(f => ModLoadOrderSettings.Write(f, order))`; on reset,
  `Clear`. Offer the existing restart dialog as for an enable change (owner question 1's default).
- Strings: add the four keys to the UI string table in all seven languages (find the table by grepping an existing
  `#PERI_menu_mods_select_all_tip`).
- Harness: `godot/Scripts/Harness/Boot/ModListCheck.cs`, option `-modorder`: with two fake mod folders (the check already makes
  `ModAlpha`, `ModBeta`), press `ModBeta`'s up arrow, assert the saved `ModLoadOrder` is `ModBeta,ModAlpha`, restart, assert the new
  process's `Mods loaded` line has that order, press reset, assert no key; screenshot. Run with `--max-fps 30`, `--audio-driver Dummy`,
  `--log-file <out>/godot.log`, temp `-saves`/`-game-settings`.
- Done when: the harness check passes, screenshot looked at, 0 warnings.

## Slice 4 (native host): load in the order

- `modhost/Runtime/NativeModuleProvider.cs`: `InstallIfEnabled` takes the ordered list; the head passes `ModSelection.LoadOrder`
  (`BootFlow.cs` call sites of `InstallIfEnabled` and `NativeBodySources.InstallIfEnabled`). With `PERIAPSIS_MODHOST_NATIVE_MODS` set,
  `ResolveFolders` returns that set reordered by `ModLoadOrder.Resolve` (installed = the variable's folders, saved order from settings
  when the head has it, defaults) and the README says the variable no longer fixes the order.
- Dependencies for the resolver: new `modhost/Runtime/ModDependencies.cs`: folder -> folders it references, from the DLLs' assembly
  references (reuse the metadata reading of `NativeModLoader.MissingDependencies`; map an assembly name back to its folder). Expose it
  so the head fills the resolver's `dependsOn` on this branch.
- `NativeModLoader.Load`: after the existing hold-backs, a stable dependency sort of `dlls` (a DLL after every DLL whose assembly it
  references; otherwise the given order). Record `FolderOf(Assembly)`.
- Tests: `modhost/Tests/NativeModLoaderOrderTests.cs` (build two tiny assemblies in the test the way existing modhost tests make test
  mods; find an example by grepping `modhost/Tests` for `TestMod`): order `[B, A]` gives B's addons first; a dependent listed first
  loads after its library. Corpus test in `FerramAerospaceFromDllTests`: standard list through the resolver -> FAR's assemblies last.
- Done when: those tests pass, quick tier passes, `godot` builds.

## Slice 5 (native host): the per-mod load barrier and the coroutine hold

- First, IL metadata only (`docs/analysis-tools` `modil`/`modsigs`, never decompiled source): check how FAR's `ConfigAdapter` starts its
  load task (`TaskFactory.StartNew` overload, `TaskCreationOptions`, scheduler argument). Record the finding in the plan's race
  section. If it uses `Task.Run`, `HideScheduler` or an explicit `TaskScheduler.Default`, stop and report: the tracker will not see it.
- New `modhost/Runtime/ModWorkScheduler.cs`: a `TaskScheduler` per mod that queues work to the thread pool
  (`ThreadPool.UnsafeQueueUserWorkItem` + `TryExecuteTask`), counts outstanding tasks (`Interlocked`), exposes `Outstanding`.
  A helper `RunUnder(scheduler, Action)` runs the action on the calling thread with that scheduler as `TaskScheduler.Current`
  (`new Task(action).RunSynchronously(scheduler)`; check that `RunSynchronously` executes inline on the caller and that the
  scheduler's `TryExecuteTaskInline` allows it).
- `EngineRuntime` (`modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`): a static `Func<MonoBehaviour, bool>? PeriapsisHoldRoutine`;
  `Advance` (and `AdvanceRoutinesOf`) skip a routine whose owner the predicate holds. No other change to the tick order.
- `NativeModuleProvider.EnsureWorld`: replace the single Instantly pass and the single post-load pass with the per-mod loops of the
  plan ("Native host" item 3). Per mod: `RunUnder(scheduler, () => StartAddons(Instantly, mod))`, `StartNow`, `RunModLoadingFrames(mod)`;
  then per mod `RunUnder(scheduler, () => post-load hooks of that mod's assemblies and live objects)`, `RunModLoadingFrames(mod)`. The
  hold predicate: the owner's assembly belongs to a mod whose scheduler has `Outstanding > 0`. `RunModLoadingFrames`: tick until that
  mod has no outstanding tasks and 25 frames in a row stepped none of its routines, cap 1,500 frames (log when hit). Keep the
  `BusyWorkers` baseline check as an extra quiet condition. The scene juggling around Instantly (LOADING then MAINMENU) stays as it is,
  around the whole loop. `PERIAPSIS_MOD_LOAD_BARRIER=0` restores the old single-pass path (the negative control; document in the README).
- Tests: `modhost/Tests/ModLoadBarrierTests.cs` as described in the plan (50 repetitions with barrier = 0 exceptions; with the hold
  off the race shows at least once, else the test is not measuring anything; keep it under 0.5 s or tag it `Slow`).
- Temporary trace (removed before hand-back): log thread ids of FAR's `BeforeLoaded`, `AfterLoaded` and `LoadGlobals` steps in one launch
  run, to confirm the tracked task is the writer. Report it.
- Done when: the tests pass, FAR test classes pass, `godot` builds with 0 warnings.

## Slice 6 (native host): measurement

- 10 `-harness launch` runs with the standard list (`modhost/README.md`) and the barrier on, 10 with `PERIAPSIS_MOD_LOAD_BARRIER=0`.
  Each run: its own fresh `-saves`, `-out`, `--log-file <out>/godot.log`, `--max-fps 30`, `--audio-driver Dummy`, low quality, its own
  install copy under `C:\tmp\2008-<what>` deleted afterwards. Count `Collection was modified` lines and ascent pass/fail per run.
- Loading time before/after (the launch JSON's totals).
- Write the numbers into the plan's Outcome, delete the known-bugs entry "FAR: LoadGlobals Collection was modified" only if 0 of 10 with
  the barrier and the control showed it at least once (else keep it and add the numbers to plan 2006's evidence table, not to known-bugs).
- Update `modhost/README.md` (one plan paragraph) and `docs/00-project-plan.md`.
