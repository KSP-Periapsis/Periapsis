# 1847: local integration of today's mod branches

**Status:** local branch `1847-mod-integration` (worktree `C:/tmp/p1847-int`, removed after the run). Merged, measured, not pushed.
Purpose: one combined state of the mod work of 2026-11-20 to measure, instead of twelve branches measured one at a time.

## Merge order and result

`git merge --no-ff`, one at a time, from `experimental-native-modssupport` (7fa43af9).

| # | Branch | Merge commit | Conflicts |
|---|---|---|---|
| 1 | 1810-firespitter-gaps | clean | none |
| 2 | 1812-kas-rope-pipe | clean | none |
| 3 | 1814-scansat-polish | clean | none (carries 1811's code, see below) |
| 4 | 1819-kopernicus-standins | clean | none |
| 5 | 1825-ker-flight-gap | clean | none |
| 6 | 1832-one-assembly-per-name | clean | none |
| 7 | 1828-tweakscale-setup | clean | none (plan doc only) |
| 8 | 1830-tweakscale-verify | clean | none (plan doc only) |
| 9 | 1841-launch-stall | `6dc454fe`, fixed in `01f576b1` | 4 files, 5 hunks (below) |
| 10 | 1842-kopernicus-zoom | `f35b5ccf` | 4 files, 5 hunks (below) |
| 11 | 1843-scansat-list-zoom | `83e5abfd` | 1 file, 3 hunks (below) |
| 12 | 1844-restock-flight | `93332dac` | 1 file, 1 hunk (below) |

1811-scansat-map was not merged. Its code was already in the integration through 1814 (which carries 1811's commits) and through 1843
(which builds on 1811). A check of 1811's seven changed files against the integration: its shader hunk (`Periapsis/Scaled Body`,
`ScaledShaderName`) and its tests are present; the three differing files differ only by later work (1821, 1843's zoom picture, 1814's test).
1817 and 1827 were not merged (parked, as instructed).

Follow-up commit `GameSettings` (1842 merge): the duplicate members of `GameSettings` made the solution fail to build; see below.

## Conflicts and how they were resolved

Each fix that two branches made on different lines was kept once. The side kept is named.

**1841 merge**
- `PartModule.cs` `GetModule<T>(index)`: 1826/1834 (main lineage) and 1841 made the same fix. Kept the main-lineage body and doc (the 1841 body is equivalent).
- `NativeWorld.cs` `GameObjectNameOf` (underscores as dots, 1822/1834 vs 1841): kept the 1841 comment; the function is `public` (the test project `modhost/Tests` calls it, `internal` did not compile there). Commit `01f576b1`.
- `FlightComputers.cs` `EditorPanels.Instance` made on first use (1839): kept 1841's getter (same behaviour as HEAD, with the reason).
- `EditorCheck.TweakScale.cs`: kept 1841's local `partName` (the environment variable of plan 1839).

**1842 merge** (1842 is based on 1837, not on the main lineage, so it brought a second set of Kopernicus stand-ins)
- `StockTypesLoadable.cs`, `CommunityFixes.cs`, `Objects.cs`: the main-lineage files (1819, 1825 and later) were kept whole, because they hold
  the richer stand-ins (`PQSCache` reads the install's `settings.cfg`, `SpaceCenter.Instance` null, `GetComponentsInChildren` list overload).
  Added from 1842 only the types the main lineage did not have: `PSystemBody`, `PSystem.rootBody`, `MaterialSetDirection`, `GenericCascadingList`,
  `RDArchivesController`, `KbApp_PlanetParameters`, `Rotato`, `MainMenu`, `MainMenuEnvLogic`.
- `World.cs` `PlanetariumCamera`: 1842's `targets` (one map object per sim body, filled by `BodyTargets()` and `AddBodyTarget`), `GetCameraTransform`
  and `max3DlineDrawDist` (this is the fix of the DivideByZero in Kopernicus's `FixZooming`); the main-lineage docs kept elsewhere.
- Tests that disagreed with the merged behaviour were changed to the merged behaviour (commit "1847: stand-in tests follow the merged behaviour"):
  - `TerrainStandInTests.Planetarium_camera_has_an_empty_target_list_and_its_own_transform`: the camera transform is one object made on first use,
    not the camera's own transform.
  - `KopernicusStandInTests.PQSCache_PresetList_...`: the preset list is empty without an install root (it reads `settings.cfg` when one is set).
  - `KopernicusStandInTests.SpaceCenter_Instance_is_made_once_...`: now asserts `SpaceCenter.Instance` is null (the main-lineage decision, callers
    test for null). **Owner decision needed:** 1837 made an instance; the two cannot both hold.

**1843 merge**
- `ScansatFlightCheck.cs`: kept the main-lineage timings (height map done near 60 s: `MapShotAt` 62, `CloseMapAt` 64, `EngineerShotAt` 68) and
  its probes. Added 1843's zoom picture as `ZoomShotAt` = 60 s (`_zoomShot`, `scansat-flight-zoom.png`). 1843's own timings (40/42/64) were dropped.

**1844 merge**
- `SerializedCopy.cs`: kept 1844's `CopyModule(from, to, fromRoot, toRoot)` (plan 1836) and re-added the main-lineage `EmptyNullStrings` (plan 1810), which the merge had dropped.

**Build fix (after 1842)**
- `GameMisc.cs` and `Deployable.cs` both defined `GameSettings.TERRAIN_SHADER_QUALITY` and `SaveSettings` (CS0102/CS0111). Kept the `Deployable.cs` copy (plan 1819); `GameMisc.cs` keeps only `MAP_MAX_ORBIT_BEFORE_FORCE2D`.

## Counts

- Build: `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors (after the `GameSettings` fix). `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier, `PERIAPSIS_KSP_INSTALL="<install>" dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, final run:
  - `Passed!  - Failed: 0, Passed: 1335, Skipped: 0, Total: 1335` (Periapsis.Data.Tests)
  - `Passed!  - Failed: 0, Passed: 189, Skipped: 0, Total: 189` (Periapsis.ModHost.Native.Tests)
  - `Passed!  - Failed: 0, Passed: 6192, Skipped: 1, Total: 6193` (Periapsis.Sim.Tests)
  - The first run had 3 failures, all in the 1842 stand-in tests named above; fixed as described.

## Measurement: `-harness launch`

Command: `PERIAPSIS_MODHOST_NATIVE=1`, godot editor console binary (double precision), `--audio-driver Dummy --max-fps 30 --log-file <run>/godot.log`,
`-install <KSP-modtest>`, the 60-entry mod list of the brief, `-mod-log info`, fresh `-saves`, temporary `-content-settings`, TEMP/TMP in a run folder.
Exit 0, under 6 minutes.

- `modExceptions.total` = **27**
- Altitude at 30 s of simulated flight: **4,029 m** (`altitudeEndMetres` 4029.3; radar altitude 4,029 m in the picture); stage 6, 70 parts.
- TweakScale error dialog: **not visible** in `harness-launch.png` (flight HUD, no dialog). The log has TweakScale ERROR lines (below), not a dialog.

Top 15 digest groups (count, mod, method, exception):

| # | n | group |
|---|---|---|
| 1 | 10 | Kopernicus `RuntimeUtility.LateUpdate` / `Force3DRendering`, TypeInitializationException |
| 2 | 3 | EVEManager `GlobalEVEManager.Awake`, ArgumentNullException |
| 3 | 2 | engine coroutine `Kopernicus.ShadowMan.DelayedInit`, InvalidOperationException (NoMatch) |
| 4 | 1 | Kopernicus `MainMenuFixer.Awake`, TypeInitializationException |
| 5 | 1 | Kopernicus `RuntimeUtility.Awake`, InvalidProgramException |
| 6 | 1 | Kopernicus `MainMenuFixer.Start`, TypeInitializationException |
| 7 | 1 | Kopernicus `RuntimeUtility.Start` (`RemoveUnselectableObjects`), TypeInitializationException |
| 8 | 1 | KSPTextureLoader `DebugMenuScreen.Start`, TypeLoadException |
| 9 | 1 | Kopernicus `Injector.Awake`, MissingFieldException |
| 10 | 1 | engine coroutine `ShadowMan.DelayedInit` / `SetShadows`, MissingMethodException |
| 11 | 1 | FerramAerospaceResearch `FARVesselAero.FixedUpdate`, NullReferenceException (`HasModuleImplementingFast`) |
| 12 | 1 | TweakScale `PrefabDryCostWriter.WriteDryCost`, NullReferenceException |
| 13 | 1 | TweakScaleCompanion `Frameworks.Waterfall.SanityCheck`, NullReferenceException |
| 14 | 1 | TweakScaleCompanion `FS.SanityCheck`, NullReferenceException |
| 15 | 1 | TweakScaleCompanion `KIAS.SanityCheck`, NullReferenceException |

The 15 groups add up to all 27 exceptions. The FixZooming DivideByZero of plan 1842 is gone from the list.

Log lines of note (not in the digest): `TweakScale: ERROR Could not check the presence of TweakScale Companion due ... AddOnVersionChecker+Versioning`;
`Timeout waiting for B9_Adapter_C125.prefab.Modules` (four TweakScale modules); `Config file not loaded (parse error): TweakScale/patches/Squad/Science.cfg`.
Both TweakScale issues are on the B9 adapter prefab, the same part plan 1834 matches.

## Open

- `SpaceCenter.Instance`: null (main lineage) versus made once (1837). The test now asserts null. Owner to choose.
- The TweakScale `Timeout waiting for ...Modules` and the Companion version check are not fixed here; they are the next measurement's question.
- Not pushed. Not merged to `main`.
