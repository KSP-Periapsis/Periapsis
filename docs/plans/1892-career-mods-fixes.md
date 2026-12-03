# 1892: career with the mods, part 2 (Custom Barn Kit levels, mission control count, harness popups)

Branch `1892-barnkit-tracker`, from `1889-career-mods` (0a54d4ed). Not pushed, not merged. Follows plan 1889, which named these causes.

## Goal

Three causes from plan 1889's open list:

1. **Custom Barn Kit (CBK) levels and prices.** The career keeps the stock figures; the mod's `CUSTOMBARNKIT` config is ignored.
2. **Mission control's active count.** The tracker reads 0 after a stock contract was accepted.
3. **Harness.** Mod popups cover the R&D window in `tech`; `config-contracts` throws when its contract pack is absent.

## 1. Custom Barn Kit: not done (the probe's findings and the open cause)

**The rule.** Plan 1728 removed the hand-written per-mod ports and set the rule: a mod is supported by the native host
(`modhost/`, ADR-020), which runs the mod's own DLL. A reader of the `CUSTOMBARNKIT` node in `sim/` or `data/` would be
a per-mod port again, so it is not written here. The path the brief allows is the one checked below.

**Probe (not committed).** A temporary test in `modhost/Tests` ran CBK's DLL on the native host (`PERIAPSIS_MOD_CORPUS` set to
`KSP-modtest`, `PERIAPSIS_MODHOST_NATIVE` path through `CorpusCopy.Provider`, `MainMenu` then `SpaceCentre` scenes). Its results:

| Figure (`GameVariables.Instance`, the DLL's `CustomGameVariables`) | Level 1 | Level 2 | Level 3 | Config (`default.cfg`) |
|---|---|---|---|---|
| VAB and SPH part count | 30 | 255 | no limit | `partCountLimit = 30, 255, -1` |
| Pad and runway mass (t) | 18 | 140 | no limit | `craftMassLimit = 18, 140, -1` |
| Pad size (x, y, z, m) | 15, 20, 15 | 28, 36, 28 | no limit | `craftSizeLimit` |
| Crew | 5 | 12 | no limit | `activeCrewLimit = 5, 12, -1` |
| Active contracts | 2 | 7 | no limit | `activeContractsLimit = 2, 7, -1` |

The limits agree with the config. The DLL reports them through overridden virtual getters on its career-variables subclass,
which the stand-in's `GameVariables` makes virtual (plan 1660). The probe also showed:

- **No upgrade prices reach the stand-in.** `Upgradeables.UpgradeableFacility` and `UpgradeableObject` instances: 0 in the
  space-centre scene. The DLL has no facility objects to re-price, so the 56000 / 225000 / 845000 and 19000 / 75000 / 282000
  upgrade costs never leave the config. Level 1 of the stand-in is the stock figure.
- **No level count reaches the career.** The four-level tracking station of the config is not seen (the career has three levels).
- The stand-in's `GameVariables` is read by nothing in the career. `FacilityLimitsTable.Current` and `FacilityPrices` keep the
  stock table (`FacilityLimitsTable.Default`, plan 423's wiki figures, and the install's prices).

**Result.** The facilities harness still shows the harness fixture (`facility-limits-fixture.txt`, invented figures), not CBK's
numbers. The brief's verify (VAB 56000 / 225000 / 845000, pad 19000 / 75000 / 282000, pad mass 18 / 140 / unlimited) is **not met**.
The mass limits 18 / 140 / unlimited do match CBK's config, and the stock table already has them, so that row only proves the
limit side.

**Next step (not in this plan).** Two parts, both in the native host:
1. Stand-in facility objects for the nine buildings in the space-centre scene (`UpgradeableFacility` with `id` and three
   `UpgradeLevels`), so the DLL's addon can set the level costs; then read `levelCost` back for `FacilityPrices`.
2. A provider method that reads the DLL's limit getters per building and level (the table above), called once the scene is up;
   the career merges it over `FacilityLimitsTable.Default` when the native layer is on. The level count comes from the
   number of upgrade costs read in step 1.

`sim/Docs/ModCompatibilityNotes.cs` now says this (the CBK row: runs from its DLL; limits agree with the config, but the career
does not read them, nor the prices or the level count).

## 2. Mission control: the tracker count was correct; the harness expected the old wording

**Cause.** The tracker (`ContractsWindow`, header from `#PERI_cw_active_count`) read `Active contracts: 1`, which is the
correct count for the one accepted science contract. The harness check in `MissionControlCheck.cs` expected the header to start
with `1 active`, a wording the string table no longer uses, so it failed on a correct read. The sim's count (`ContractEngine.ActiveCount`,
`ContractModel.ActiveContracts`) was right all along. The fault was in the harness, and it is on `main` too (the same check).

**Fix.** The two header checks compare with the table's own text (`OwnText.Get("#PERI_cw_active_count", "1")` and
`#PERI_cw_none_active`), so they follow the language and the string table.

**Verify.** `mission-control` run after the fix: `passed: true` (run `C:/tmp/p1892-mc2/out`, the header read `Active contracts: 1`).
The first `tech` run also showed a second stale expectation: the tree's pan check assumed a pan limit of three view widths. The
clamp (`TechTreeCanvas.ClampPan`) allows the tree's own extent at the zoom (-4,545 px here, past -3 x 1,500 px); the check now asks
that a second huge pan stops where the first one did.

## 3. Harness

- **Mod popups in `tech`.** `EditorCheck.Tech.cs` gets `CloseModPopups()`: it lists the native layer's windows (owner, title,
  buttons) in the log, and clicks the OK, Close or Cancel button of a window whose owner or title names Kerbal Changelog or
  Kopernicus. It runs before the R&D click in the sandbox step and before the Basic Rocketry click (with 0.3 s of wait).
- **`config-contracts` without its pack.** The offer step checks that `inner_planets` is in the loaded Contract Configurator
  set; when it is not, the scenario fails with the reason and ends (`Fail`), not with a null reference at the walk.

## Build and tests

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier: see the Outcome.

## Harness runs

Launch: Godot editor double binary, `--log-file <out>/godot.log --max-fps 30 --audio-driver Dummy`, `-install KSP-modtest`,
`-mods` the 62 entries (Squad, SquadExpansion, the ModuleManager and Scale_Redist DLLs and the 58 GameData folders), `PERIAPSIS_MODHOST_NATIVE=1`,
`PERIAPSIS_QUALITY=0`, `-mod-log info`, fresh `-saves`, `-content-settings` a temp file, TEMP/TMP under `C:/tmp/p1892-*`.

| Scenario | Before (plan 1889) | After (this plan) |
|---|---|---|
| `mission-control` | failed: "tracker must count the active contract" (read `Active contracts: 1`) | passed (`C:/tmp/p1892-mc2/out`) |
| `tech` | failed at the pan check after popups blocked the clicks | passed (`C:/tmp/p1892-tech2/out`); the popup lines show the Changelog and two KopernicusFail windows closed |
| `config-contracts` | passed: false, then a null reference in step 13 | failed cleanly: "inner_planets is not in the install: its contract pack is absent (3 configured contract types loaded)" |
| `facilities` | failed (fixture figures) | still failed, same fixture: the launch pad's 32.61 t fixture limit and the part count checks; CBK's figures not shown (section 1) |

Quick tier (`PERIAPSIS_KSP_INSTALL` set), final run: Data 1335 of 1335 passed, ModHost.Native 292 of 292 passed, Sim 6192 of 6193
passed (1 skipped). An earlier run under load had one failure in a 168 ms frame-profiler timing test
(`LargeCraft401Tests.FrameProfiler_logs_a_slow_frame...`); it passed alone (6 of 6) and in the final run.

## Outcome

- Mission control and tech harness scenarios pass on this branch; config-contracts fails with its reason when the pack is absent.
- Custom Barn Kit: the career still reads stock figures. The DLL's limits match its config, and the open cause is in section 1.
  The verify in the brief (56000 / 225000 / 845000 and 19000 / 75000 / 282000 prices) is not met; the facilities harness still
  uses its fixture.
- Commit: see the report (one commit on `1892-barnkit-tracker`, not pushed, not merged).
