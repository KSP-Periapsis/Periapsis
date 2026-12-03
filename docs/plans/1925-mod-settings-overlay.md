# 1925: a harness run's mod writes stay out of the install (the start-menu provider)

**Branch:** `1925-mod-settings-overlay`, from `origin/experimental-native-modssupport` (400e01c0). Committed locally, not pushed.
**Builds on:** plan 1912 (`ModWriteOverlay`), plan 1920 (`ProtectHarnessInstall`), plan 1917 (the MechJeb ascent run).

## Goal

A MechJeb ascent harness run and a launch run against the mod corpus (`-install <corpus>`, read only) change no file under the corpus's
`GameData` and `Logs`, and the mods still read their shipped settings.

## Problem

Plan 1920 protects a harness install, but the corpus still got the mods' settings and logs: `GameData/MechJeb2/Plugins/PluginData/MechJeb2/`
(`mechjeb_settings_global.cfg`, `mechjeb_settings_type_Kerbal X.cfg`), KerbalEngineer logs and `Settings/*.xml`, `SCANsat/PluginData/Settings.cfg`,
`001_ToolbarControl/PluginData/ToolbarControl.cfg`, the Kerbal Alarm Clock `settings.cfg`, `ModuleManager.ConfigCache` and friends, `Logs/Kopernicus/*`,
`Logs/ModuleManager/*`, `ContractConfigurator/log/ScanSatOfficial/*`.

### Cause

The head builds its first mod provider on the start menu, not in the flight. `BootFlow` calls `NativeBodySources.InstallIfEnabled` (the menu's
body preload, `godot/Scripts/Boot/BootFlow.cs`), which builds a `NativeModuleProvider` over the install. At that point nothing had set the
protection: `Boot.cs` called `ProtectHarnessInstall` and `SetModOverlayRoot` only at the flight start, after the menu's provider existed.
Three effects follow:

- The provider's constructor found no protected install, so the mods' root was the install. Its DLLs were loaded from `<install>/GameData/...`
  (`_pluginGameData = _gameData`). `IOUtils.GetFilePathFor` (the `PluginData` folder, from the DLL's own location through `GameHooks.AssemblyPaths`)
  therefore pointed into the corpus for the whole session, whatever the root became later.
- Every mod that writes at start-up (Kopernicus's logger and mesh cache, ModuleManager's cache, ToolbarControl, KerbalEngineer, SCANsat, Kerbal
  Alarm Clock, ContractConfigurator's ScanSat logs) wrote through `KSPUtil.ApplicationRootPath`, which was the install then.
- The overlay folder was never created in the run (`<saves>-mod-overlay` absent), and the `-saves` overlay root was also set late, so a provider
  built on the menu would have used a folder under the user's temp path.

**Identification (metadata only, no decompiled source).** `docs/analysis-tools/modsigs` on `GameData/MechJeb2/Plugins/MechJeb2.dll`: member references
`KSPUtil.get_ApplicationRootPath`, `System.IO.Path.Combine`, `System.IO.Path.GetDirectoryName`, `System.Reflection.Assembly.get_Location`,
`System.Reflection.Assembly.GetExecutingAssembly`, and the user string `GameData/MechJeb2/Plugins/PluginData/MechJeb2`; the setting file names are
`mechjeb_settings_global.cfg` and `mechjeb_settings_type_` + the vessel type. The stand-in's `IOUtils.GetFilePathFor` (the DLL's folder + `PluginData`
+ the DLL's name) produces the same shape. KSPe's origin check (`KSP-Recall`: "origin != Application Root") reads the install through
`Assembly-CSharp`'s `Assembly.Location`, which the stand-in also answered with the install (fixed in change 3).

**Reproduction.** A temporary copy of the modded install (`cp -a`, 8.6 GB, under a run folder, deleted before the report), the MechJeb ascent
(`-harness editor-part-mods -mods-flight-computers -mods-autopilot ascent`, the 55 folders of plan 1891, `PERIAPSIS_MODHOST_NATIVE=1`), with a
snapshot of size and mtime before and after:

| Run | Code | Copy files changed | Overlay folder |
|---|---|---|---|
| exp1 | 400e01c0 (before this plan) | **131** (the set in the Cause section) | not created |
| exp2 | changes 1 and 2 | 0 | created (the seeded copies and the run's writes) |

The exp1 set is the same set plan 1912 reported as written into the corpus.

## Fix

1. **The overlay root and the harness protection are set first** (`godot/Scripts/Boot.cs`, top of `_Ready`, after the arguments are read): `-saves`
   gives the overlay root (`SetModOverlayRoot`), and any `-harness` run with an install (`Request?.InstallRoot`, else `-install`) calls
   `ProtectHarnessInstall`, before any provider exists. The later call for the install from `content-root.json` stays. The later `-saves` call is removed.
2. **A harness install stays protected whatever `PERIAPSIS_MOD_CORPUS` names** (`modhost/Stubs/Assembly-CSharp/ModWriteOverlay.cs`): the set
   `HarnessInstalls` is checked by `IsProtected` as well as the variable. A shell that names another corpus no longer leaves the harness's install
   writable. The variable is still kept when set (plan 1920's rule).
3. **`Assembly.Location` of `Assembly-CSharp` goes through the mods' root** (`modhost/Stubs/Assembly-CSharp/AssemblyLocation.cs`): a walk up from it
   (KSPe's origin) finds the overlay's `GameData`, the same root `KSPUtil.ApplicationRootPath` gives. Without this, `KSP-Recall` logged
   "origin != Application Root" with the corpus as its origin.

Nothing else changes: the mods' root, `Seed` (the copy of the non-content files of the named folders, shipped settings included), `ModsRootFor`,
the other stand-ins. A player's own game never calls `ProtectHarnessInstall` (only the harness scenarios do).

## Tests

- `modhost/Tests/ModWriteOverlayHarnessTests.cs`: `Plan_1925_a_harness_install_stays_protected_when_another_corpus_is_named` (the harness install is
  protected while another corpus is named; a player's install is not). With the two plan 1920 tests:
  `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter ModWriteOverlayHarnessTests`: 3 passed.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the reference install: three
  `Passed!` lines, 0 failed (Data 1335; ModHost 338 passed, 7 skipped; Sim 6196 passed, 1 skipped).
- Builds with `--no-incremental`: `godot/Periapsis.Godot.csproj`, `modhost/Runtime`, `modhost/Tests` and `sim/Periapsis.Sim.csproj`: 0 warnings, 0 errors.

## Harness evidence

All runs: `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` set to the same 55-folder list of plan 1891, `--max-fps 30
--audio-driver Dummy --log-file <run>/godot.log`, fresh `-saves` and `-content-settings` per run, run folders under one temporary folder.

**Copy of the corpus (isolated: no other process uses it).**

| Run | Code | Copy files changed | `modExceptions` | apoapsis, periapsis (m) |
|---|---|---|---|---|
| exp1 | 400e01c0 | 131 | 6 | 80,084 / 79,406 |
| exp2 | changes 1 and 2 | 0 | 6 | 80,100 / 79,424 |
| exp4 | changes 1 to 3 (final) | 0 | 7 | 80,111 / 79,413 |

**The real corpus (KSP-modtest, read-only, final code). These runs share the install with other agents' runs, so the diff is not clean evidence on its own.**

- Ascent (`final-ascent/out2`, 11:45 to 12:02): 131 corpus files changed, all between 11:59 and 12:01. Two other Godot processes were running against
  the same install from 11:58:17 (plan 1927's `ascent-1` run, `--log-file C:/tmp/p1927-runs/ascent-1/out/godot.log`); they are the writers. This
  run's own `godot.log` names the corpus only in reads (`Physics.cfg`, the missing `PartDatabase.cfg`, the install, the craft); its mods' root was
  the overlay (its ModuleManager log and the KerbalEngineer bundle path are under `saves2-mod-overlay`), and its log has no
  "origin != Application Root" line (change 3). Its `modExceptions` 7, apoapsis 80,089 m, periapsis 79,365 m.
- Launch (`final-launch/out2`, 12:04 to 12:09): 2 corpus files changed, `MechJeb2/.../mechjeb_settings_global.cfg` at 12:07:26 and
  `mechjeb_settings_type_Kerbal X.cfg` at 12:09:14. This run wrote the same two files into its own overlay (`saves2-mod-overlay`) at 12:07:33, and no
  later; the corpus versions have other sizes, so another process wrote them. Plan 1928's `base1` launch (`-harness launch`, `-install` the corpus
  from the log, started 12:05:46) was running then.

**So: this plan's runs wrote 0 files to the corpus (overlay evidence and the logs), but the corpus diff of the real runs is not 0** because other agents'
runs wrote to the same install during the window. A clean 0 on KSP-modtest needs the install to be idle, or a copy of it.

The exception count (6 or 7) is the plan 1917 open list (TweakScale, Kopernicus `StarLightSwitcher` and `ShadowMan`, KSPCommunityFixes); it is
not a write problem and this plan does not change it.

## Open

- The corpus writers of this window (plan 1927's `ascent-1` and plan 1928's `base1`) are not this plan's runs; their code was not checked. They write the
  MechJeb settings and the start-up logs into the shared install, which is the bug of this plan on other branches.
- The exception check (6 to 7 in the ascent) is the plan 1917 open list.
- The overlay is not removed at the end of a run (the `-saves` sibling; its owner deletes it with its saves, as plan 1912 notes).
