# 1912: modhost tests and harness runs never write into the mod corpus

**Branch:** `1912-modhost-tests-no-corpus-writes`, from `origin/experimental-native-modssupport` (4756864e). Not pushed.
**Builds on:** plan 1659 (the corpus guard, `CorpusCopy`), plan 1909 (its "Corpus writes" note names this cause).

## Goal

A test run or a harness launch against the mod corpus (`PERIAPSIS_MOD_CORPUS`, the owner's `KSP-modtest`) must change nothing in it. The
corpus guard of plan 1659 has to pass with the MechJeb and Kerbal Engineer classes in one process, and a harness launch with the full mod list
has to leave the corpus as it found it.

## Cause

The mods see their root through `KSPUtil.ApplicationRootPath`, which returns `GameHooks.InstallRoot`. That one static is also the content root
(textures, `ScaledSpaceTextures`, the install's models). Two things set it to the corpus:

- `NativeWorld` set it to the database's root, and the plugin-root override that plan 1642 added only ran when the world was given a plugin
  root. A world made without one (a collection fixture, a test that builds a world directly) left the corpus as the mods' root, so the mods
  wrote `ModuleManager.ConfigCache`, `ToolbarControl.cfg`, the MechJeb and KER settings and logs into the corpus.
- A harness launch (`-install <corpus>`) passes no plugin root at all, so every mod write went to the corpus.

`CorpusCopy` (plan 1659) redirected only the plugin root for the tests that used it, which is why the guard only failed when a neighbouring
test built a world without one.

## Design

Mods read with `System.IO`, so a stand-in cannot redirect a mod's reads one by one. What is redirectable is the root the mods see, so the
mods' root is an overlay:

- `ModWriteOverlay` (`modhost/Stubs/Assembly-CSharp/ModWriteOverlay.cs`, in the stubs project because `GameHooks` is there). When
  `PERIAPSIS_MOD_CORPUS` names the install a provider or world is given, `ModsRootFor` returns a per-run overlay with the named mod folders
  copied in. The copy is the non-content files (everything except `.mu .dds .mbm .wav .ogg .tga`, which the content side reads from the
  corpus), `Physics.cfg` and `Squad/Resources`, each folder once per process. Without the variable (the owner's own game) nothing changes.
- `ModWriteOverlay.ModsRoot` is what the mods see: `KSPUtil.ApplicationRootPath` (`Calendar.cs`), the mods' loader (`Loader.cs`: the url of a
  DLL and the ModuleManager lookup) and the GameDatabase folder (`Science.cs`, `UrlDir root`). The mods' DLLs load from the overlay, so
  `AssemblyLocation` and `IOUtils.GetFilePathFor` (the `PluginData` folder) are in the overlay too.
- `GameHooks.InstallRoot` stays the corpus: it is the content root (texture stand-ins, `ScaledSpaceTextures`, `FindFile`, the render texture
  lookup), only read.
- `NativeModuleProvider` and `NativeWorld` set `ModsRoot` through `ModsRootFor` where they used to set `InstallRoot` to the plugin root.
  `CorpusCopy` copies (pluginRoot given) keep working unchanged.
- Where the overlay lives: `ModWriteOverlay.RootOverride`. The test host sets it to `<test run folder>/overlay` (`CorpusGuard` snapshot
  time). The head sets it to `<-saves>-mod-overlay` (`Boot.cs`, through `NativeModuleProvider.SetModOverlayRoot`), a folder beside the run's
  saves. With neither, a folder under the temp path for the process.

**Deviation from the brief.** The brief asked for a read overlay that falls back to the corpus file by file. A mod's `System.IO` reads cannot
be intercepted, so a file-by-file fallback is not reachable. The overlay is instead a copy of the text the mods read, taken when a folder is
first named; content is read from the corpus by its own root. The cost is the copy: text only, measured below.

## Changes in this pass (2026-11-21)

- `ModsRoot` remembers the install it was made for (`_modsRootInstall`); `ModsRootOr` uses it only for that install, so a root left by an
  earlier test cannot be picked up by a later one. `ModWriteOverlay.Restoring()` restores `GameHooks.InstallRoot`, `ModsRoot` and that key when
  disposed. Used by `ModuleManagerLoaderTests`, `ScansatFlightTests`, `TextureStandInTests` (in its constructor and `Dispose`) and two tests in
  `TweakScaleFromDllTests`.
- A plugin root that is the protected corpus itself gets the overlay. `ProceduralPartsFromDllTests` (3) and `TweakScaleFromDllTests` (4) pass the
  corpus as both install and plugin root; that root was the mods' root, so the mods wrote into the corpus.
- `NativeLoadCensus.Run` (the census tests, `ModLoadCensusTests` and the census in `TweakScaleFromDllTests`) reads a protected corpus through
  the overlay: a census runs each DLL's type initialisers.
- `Loader.PresentedModuleManager` with no install root reads the stock GameData through `ModWriteOverlay.ReadGameData`; `GameHooks.StockGameData`
  is the corpus in a provider, so ModuleManager was loaded from the corpus there.
- Step 1 of the brief: no test calls `Assembly.LoadFrom` on a corpus path. `PluginDataDllsTests` line 116 loads from its own temp root.
  `RestrictedBinaryFormatTests` reads the corpus DLL bytes through `ModAssemblyRewriter.Rewrite` and writes nothing.
- Temporary load tracing (`P1912TRACE`, a file under `C:/tmp`) was used to find the corpus-path loads above. Removed before the commit.

## Outcome (partial: the goal is not met)

**Checks that pass**

- Build: `modhost` test project, clean build (`--no-incremental`): 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines, 0 failed. Data 1335 passed. ModHost 326
  passed, 7 skipped. Sim 6196 passed, 1 skipped.
- Harness `-harness launch` (`--log-file`, `--max-fps 30`, `--audio-driver Dummy`, `PERIAPSIS_MODHOST_NATIVE=1`,
  `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` both set to the same 58 folders: every `GameData` folder of the corpus except `Squad` and
  `SquadExpansion`; the plan named no list). The overlay was `<run folder>/saves-mod-overlay`. Corpus snapshot before and after the run: **0
  files changed** (13,007 files). The launch did not lift off: altitude 5.85 m and 0 stage presses after 30 s. The log says
  `PartDatabase.cfg not loaded` (the corpus has no `PartDatabase.cfg`) and 39 logged mod exceptions. Not investigated; a baseline launch of the
  same scene was not run (the brief asked for one launch).

**Checks that do not pass**

- The corpus is still written by the modhost tests. Final targeted run (17 classes, the final code): 54 failed, 33 passed, 110 corpus-guard
  messages, **119 corpus files changed** in its window. The files: `GameData/ModuleManager.ConfigCache`, `ModuleManager.ConfigSHA`,
  `ModuleManager.Physics`, `GameData/001_ToolbarControl/PluginData/ToolbarControl.cfg`, 92 files under
  `GameData/ContractConfigurator/log/ScanSatOfficial/`, `GameData/KerbalEngineer/KerbalEngineer.log` and five `Settings/*.xml`,
  `GameData/SCANsat/PluginData/Settings.cfg`, `GameData/TriggerTech/KerbalAlarmClock/Plugins/PluginData/settings.cfg` (and its `.err` copy),
  five `GameData/MechJeb2/Plugins/PluginData/MechJeb2/mechjeb_settings_*.cfg`, `GameData/Kopernicus/Cache/mesh.hash`, the Kopernicus logs,
  `GameData/ModuleManager/` logs and `MiniAVC-V2.log`.
- Before the census fix, the traced runs showed mod DLLs loaded from raw corpus paths (census, and MechJeb, SCANsat and TweakScale companions).
  After it, a traced run of 232 mod loads (the 14-class filter, before `ReadGameData`) had none from a corpus path, and the guard still fired
  98 times. The writer path is not identified.
- The full modhost project was **not completed**. Two runs were stopped at about 265 and about 250 results (the project's serial test time is
  about 61 minutes, and two runs shared the machine with other agents). The baseline stopped at 185 passed, 249 failed (against a copy of the
  corpus, with its own guard writes). Neither is a complete comparison.
- Baseline comparison of the named failures (`origin/experimental-native-modssupport` at 4756864e, against a copy of the corpus; the same 14-class
  filter, before the `ReadGameData` change): 29 failing tests in both runs, so these are pre-existing on the baseline: `TweakScaleFromDllTests`,
  `SmokeScreenEffectsTests`, `RasterPropMonitorTests`, `NearFutureSolarFromDllTests`, `NearFutureReactorTests`, `TerrainStandInTests`,
  `RestrictedBinaryFormatTests`, `PluginDataDllsTests`, `TextureStandInTests`, `ModuleManagerLoaderTests`. Their failure messages were not all
  read, so their causes (the guard's message, or an assertion) are not sorted. The branch has 8 failures the baseline does not:
  `ScansatFlightTests` (6) and `ScaledSpaceFaderTests` (2); their messages are the corpus guard's ("the mod corpus was changed").

## Open

- Find the path that writes the corpus files listed above. Not a corpus-path `LoadMod` (traced). Candidates not yet checked: a mod that builds a
  path from `GameDatabase`, `KSPUtil` or `Application` members other than `ApplicationRootPath`, and any code that caches the install root before
  the overlay is set.
- The guard's 29 pre-existing failures need their own causes (the message names the guard, so the functional assertions are still unknown).
- A harness launch with the full list does not lift off in this corpus (no `PartDatabase.cfg`). A baseline launch is needed to say whether this is
  new.
- The corpus files changed in this work are not restored. The copy of the corpus taken for the baseline (`C:\tmp\p1912-basecorpus`) was removed
  with the other temp folders; restoring the files needs the owner's say-so or a fresh copy of the install.
- A mod that reads a content file (a `.mu`, `.dds`) by a path it builds from `ApplicationRootPath` finds nothing in the overlay. None seen in the
  runs; a content read goes through the content root.
- The overlay is not removed at the end of a harness run (the `-saves` sibling); the run's owner deletes it with its saves.
