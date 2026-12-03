# 1878: second local integration of tonight's mod branches

**Status:** local branch `1878-mod-integration-2` (worktree `C:/tmp/p1878-int`, removed after the run). Merged, built, tested, measured once. Not pushed, not merged to `main`.
Purpose: one combined state of the mod branches of 2026-11-21 to measure. Base: `1875-kopernicus-sunflare` (0c8d40c6), the branch that already carries 1847's integration lineage.
Method as in plan 1847: `git merge --no-ff --no-edit`, one at a time, in the order of the brief; each branch checked with `git merge-base --is-ancestor` first.

## Merge order and result

| # | Branch | Result | Conflicts |
|---|---|---|---|
| 1 | 1871-kis-slots-kas-events | merged clean | none |
| 2 | 1873-nfe-reactor-fuel | merged clean | none |
| 3 | 1872-mechjeb-cutoff | merged clean | none |
| 4 | 1874-mechjeb-closed-orbit | merged clean (plan doc only) | none |
| 5 | 1850-ker-fuel-sources | merged clean | none (carries 1827's plan doc) |
| 6 | 1852-far-climb-pilot | merged clean | none |
| 7 | 1858-launch-hang | merged clean | none |
| 8 | 1856-firespitter-thrust | merged, 1 conflict | `modhost/Tests/KopernicusStandInTests.cs`, 1 hunk |
| 9 | 1860-mod-wheel-spring | merged clean (plan doc, `docs/02` line) | none |
| - | 1843-scansat-list-zoom | **skipped**: already contained in the base (`merge-base --is-ancestor`) | - |
| 10 | 1846-scansat-database | merged, 1 conflict | `godot/Scripts/Harness/Flight/ScansatFlightCheck.cs`, 2 hunks |
| 11 | 1877-kas-rope-pull (added by the coordinator after the first build; commit 6e1bd58a) | merged clean (not contained: 1 commit ahead) | none (adds `docs/plans/1877-kas-rope-pull.md`, `KasCableCheck.cs`, `DemoFreePlaySession.VesselLinks.cs`) |

Not merged, as instructed: 1855-data-prefabs, 1853-ondemand-prefabs, 1827-ker-fuel-pool (its plan doc arrived with 1850), 1817-mod-wheel-spring.

## Conflicts and how they were resolved

**1856 merge, `KopernicusStandInTests.cs`:** `PQSCache_PresetList_without_an_install_root_is_empty`. The base has `PQSCache.ReadPresetList("")`; 1856 wrote the same call through a local `string? missingRoot = null` with a comment. Same behaviour; kept the base line, dropped the 1856 local. One copy.

**1846 merge, `ScansatFlightCheck.cs`:** 1846 (based on 1843, which carried its own timings 40/42/64 and no 1811/1814 probes) and the base (1811/1814 timings) disagree on the timeline. Following plan 1847's precedent, the main-lineage timings were kept and 1846's additions were added:
- Kept from the base: `MapShotAt = 62`, `CloseMapAt = 64`, `EngineerShotAt = 68`, the `ProbeBuild` / `LogBuildLabels` diagnostics (every 4 s to 62 s), `BigMapToggle`, `ZoomMapToggle`.
- Dropped from 1846: its `EngineerShotAt = 64` (the base's 68 kept).
- Added from 1846: `ZoomRefreshAt = 40` and its one-off `RefreshZoomMap` call (the fix of plan 1846: the zoom map is a snapshot), the reflection probe `Probe` every 5 s from 10 s to 70 s with its constants (`ProbeFirstAt`, `ProbeEvery`, `ProbeLastAt`, `ProbeLastIndex`, `_probeIndex`, `AllMembers`), and `ComponentObjects` in `NativeModuleProvider.cs` (auto-merged).
- The probe and the build diagnostics both run; they read the same SCANsat state at different times. Not de-duplicated, because each is a separate measurement the base or 1846 asked for.

**Duplicates checked:** the brief's known duplicate families (`GameObjectNameOf`, `GetModule<T>(index)`, `SerializedCopy.CopyModule`, the Kopernicus and MechJeb stand-ins) were checked by grep: one definition each (`NativeWorld.GameObjectNameOf`, `PartModule.GetModule<T>(int)`, `SerializedCopy.CopyModule`). The build reports no duplicate member or type (CS0101/CS0111), so no stand-in type disagreement had to be resolved by IL inspection.

## Counts

- Build: `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier, `PERIAPSIS_KSP_INSTALL="<install>" dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"`:
  - `Passed!  - Failed: 0, Passed: 288, Skipped: 0, Total: 288` (Periapsis.ModHost.Native.Tests; base run had 189)
  - `Passed!  - Failed: 0, Passed: 1335, Skipped: 0, Total: 1335` (Periapsis.Data.Tests)
  - `Passed!  - Failed: 0, Passed: 6192, Skipped: 1, Total: 6193` (Periapsis.Sim.Tests)
  - No merge error needed a test fix.

## Measurement: `-harness launch`

Command: `PERIAPSIS_MODHOST_NATIVE=1`, godot editor console binary (double precision), `--audio-driver Dummy --max-fps 30 --resolution 1600x900 --log-file <run>/godot.log`, `-install <KSP-modtest>` (read only), the 60-entry mod list of the brief, `-mod-log info`, fresh `-saves`, temporary `-content-settings`, TEMP/TMP and output in `C:/tmp/p1878-*`. Exit 0, about 5 minutes. Run in the background (the repo's rule, `-harness` implies background; the brief asked for FOREGROUND, which AGENTS.md forbids for agent runs).

- `modExceptions.total` = **4** (the four TweakScale and Companion coroutine NullReferenceExceptions in `top`).
- The `digest` groups sum to **875** exceptions: `x798` and `x71` MechJeb `MechJebModuleCustomInfoWindow.DrawGUI` (through `SimVesselBuilder.UpdateLinks`, `Dictionary.get_Item`), plus five singles (Kopernicus `PostApply` 1, TweakScale `PrefabDryCostWriter.WriteDryCost` 1, TweakScaleCompanion `Waterfall`, `FS`, `KIAS` `SanityCheck` 1 each). The `total` field and the digest disagree; this is reported as found, not reconciled. The 27 of plan 1847 was the sum of its digest, so the MechJeb window exceptions are new in this combined state and are the first item for the next plan.
- Digest groups: 7 (1847: 15). Kopernicus exception groups: 1 (1847: 10 `RuntimeUtility.LateUpdate` plus 5 others; plan 1875's own digest is 4).
- Altitude at the end of the run: **4,029.3 m** (`altitudeEndMetres` 4029.3126, stage 6), the same as the 1847 run.
- Log: 2,666 lines mention MechJeb.

## Open

- The `total` versus digest sum (4 versus 875): find which counter the harness reads before any digest count is quoted as a total.
- The MechJeb window exception (`SimVesselBuilder.UpdateLinks` during `DrawGUI`): a combined-state failure, not in any single branch's measurement. Not fixed here.
- Not pushed. Not merged to `main`.

## Addendum: 1877-kas-rope-pull added at the end

- Merged after the list above (coordinator request), `git merge --no-ff`, clean, 0 conflicts. Not contained in the base (1 commit ahead).
- Build after the merge: `dotnet build Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.
- Quick tier after the merge: `Passed! 1335` (Data), `Passed! 288` (ModHost.Native), `Passed! 6192, Skipped 1, Total 6193` (Sim).
- The `-harness launch` measurement above is from the state before this merge; it was not repeated.
