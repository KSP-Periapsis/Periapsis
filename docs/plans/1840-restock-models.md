# 1840: editor-stack with the full mod set: ReStock's clamp models

**Status:** on branch `1840-restock-models` (based on `1838-editor-stack-mods`). Committed, not pushed, not merged.
**Outcome:** the 9 "clamp N has no truss to measure" failures are fixed (cause: our clamp reader did not recognise ReStock's renamed launch
clamp module, so no tower was ever unfolded). The full-mod `editor-stack` goes from **15 failures to 6**. The stock-only baseline is unchanged
(3 failures, the same messages). The remaining 6 are classified below and not fixed here.

## Question

Plan 1838 left 15 `editor-stack` failures with the full mod set, 12 of them mod-caused: 9 "clamp N has no truss to measure", 2 stacked-part gaps
(ComSat Lx `fairingSize1 -> fuelTankSmall`, Z-MAP `fairingSize1 -> fuelTank_long`), "the fairing did not deploy in 40 stage presses", and the
ReStock `ModuleRestockDepthMask.UpdateAllMaterials` NRE (21 logged). For each: is it our side reading names ReStock's model does not have, a
stand-in gap, or the check assuming stock models?

## Measurements

Every run: `-harness editor-stack`, `--max-fps 30 --audio-driver Dummy`, a fresh `-saves`, temp under `C:\tmp\p1840-*`, foreground.

| run | editor-stack failures | the messages |
|---|---|---|
| full mod set, 1838 code (`1cd0f4d4`) | **15** | 9 "no truss", 2 gaps, 3 fairing heights, 1 deploy |
| full mod set, this plan | **6** | 2 gaps, 3 fairing heights, 1 deploy |
| stock only, reference install, 1838 code | **3** | Ariane 5 (6.79 m required, 7.17 drawn), ComSat Lx (1.87, 2.11), Z-MAP (5.37, 5.57) |
| stock only, reference install, this plan | **3** | the same three messages |
| `KSP-modtest`, no `-mods`, native host off (1838 code) | 4 | the three heights and the deploy: not a stock run, see below |

Full mod set, `-mods` as in the brief, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`. The clamp fix changed nothing else in the list.

ReStock exceptions in the full-mod log: `ModuleRestockLaunchClamp` 0 (plan 1836 measured 43 before its fix; this plan does not change them);
`ModuleRestockDepthMask.UpdateAllMaterials` 21 in both the 1838 and this run (not fixed).

## The 9 "no truss" failures: our side, fixed

`LaunchClampData.TryReadPart` accepted a `MODULE` only if its name was a stock clamp name (`LaunchClamp`). Plan 1728 removed the mod aliases, so
ReStock's `ModuleRestockLaunchClamp` (the module `Patches/Structural/restock-structural-launchclamp.cfg` swaps in) was not a clamp.
`LaunchClampNodes.Capture` returned null, no tower rig was built, and `EditorScene` had no clamp to unfold. The check then found no truss.

The screenshots show the consequence, not just the check: `editor-stack-Kerbal-X-clamps.png` before the fix shows ReStock's clamp boxes
floating mid-height with no tower down to the floor; the stock clamps in the stock run reach the floor. ReStock's own girder (`obj_girder`) is
3.1 m and stays where the model puts it.

Fix: `data/Parts/LaunchClampData.cs`, `TryReadPart`. A `MODULE` is a clamp when its name is a clamp name or when it names the two tower transforms
(`trf_towerStretch_name` and `trf_anchor_name`), which only a launch clamp's config does (census: five keys, one occurrence each). No mod name is
added to the family table, so the plan 1728 rule (no per-mod alias) holds, and `ModRegistryTests` (`ModuleRestockLaunchClamp` is not a clamp
name) still passes. The existing `LaunchClampNodes` then reads ReStock's girder through `trf_towerGirder_name` (plan 1568), which is what that plan
already did before 1728.

After the fix: all 9 ReStock clamps are unfolded and their truss ends at the floor (`aboveFloor` 0 in `harness-editor-stack.json`, the
check's band is -0.05 to 0.15 m), and `editor-stack-Kerbal-X-clamps.png` shows the girders down to the floor.

Side effect (intended): `LaunchClampData.HasClamp` is now true for ReStock's clamp, so the limits and cost treat it as a clamp (no part, no mass
in the part limit, cost kept), as plan 1513 wants for a clamp module. Before, it counted as a part.

**Not checked here:** flight. `LaunchClampNodes.Capture` is also used by flight (`VesselNodes`), so ReStock's clamp now unfolds in flight too. ReStock's
own `LateUpdate` also drives its tower in flight; if the two fight, the picture flickers. This plan did not run a flight scenario (the brief
named editor-stack only). A `launch` or `pad-idle` run with the full mod set is the next check.

## The 6 that remain: classified, not fixed

**Stacked-part gaps (2): ReStock's art, the check is right.** ComSat Lx gap 0.077 m (`fairingSize1 -> fuelTankSmall`), Z-MAP gap 0.174 m
(`fairingSize1 -> fuelTank_long`). The gap is measured between the drawn boxes. The fairing base and the tanks are ReStock models
(`ReStock/Patches/Payload/restock-fairing-bases.cfg`, `ReStock/Patches/FuelTank/restock-fueltanks-125.cfg`: `!MODEL {}` and a new `MODEL`), and their
drawn ends sit at ReStock's heights, while the stack nodes are stock. Our side draws the model the part uses; there is no stand-in and no name
misread here. The check assumes stock models, so the gap is the mod's art. Not changed: a looser check would also hide a real stack gap on stock
parts. The next step is a decision by the owner (accept ReStock's offset, or move the check to the model's own node).

**Fairing height, ComSat Lx (1): the mod's base.** Stock drew 2.11 m against 1.87 m required (already failing in stock). With ReStock it draws
3.08 m. The extra ~1 m is in the drawn box, and the box includes the fairing base, which ReStock replaces. Z-MAP, also `fairingSize1`, draws 5.57 m
in both runs, so the difference is ComSat's own craft or its base, not the part alone. Not traced further.

**Fairing height, Ariane 5 and Z-MAP (2): stock.** Failing in the stock run as well (7.17 vs 6.79 and 5.57 vs 5.37). Belongs to `main`, as plan 1838
recorded. Not changed.

**Fairing did not deploy in 40 stage presses (1): not the native host.** The same failure appears in a run with `KSP-modtest` and no `-mods` and
with `PERIAPSIS_MODHOST_NATIVE` unset (the three heights and this one). That run loads every GameData folder of `KSP-modtest` (the log's
`GameData folder ... (mod)` lines, 152 B9 parts among them), so it is not stock either. The reference install's stock run deploys. The cause is in
the modded configs or the stage layout they produce, not in the native host. Not traced: the harness does not record the stage counter or the
fairing readouts when it fails.

**ReStock `DepthMask.UpdateAllMaterials` NRE (21): open.** Thrown from `ModuleRestockDepthMask.OnStart` at part create (`NativePartHost.Create`,
`NativeWorld.cs:897`, from `SupplyEditorCraft`). The NRE is inside the mod's method, on a field the stand-in leaves null. The part name is not in
the log line, so the field and the part are not named here. Next step: log the part name at the failing `Create` in `modhost` (a probe, reverted),
then check the field against the part's `ModuleRestockDepthMask` config (`maskTransform`, plan 1788's `ConfigDepthMasks`).

## Changes

- `data/Parts/LaunchClampData.cs`: `TryReadPart` recognises a clamp by its tower transforms as well as its module name.
- `tests/Periapsis.Sim.Tests/LaunchClampLimitsTests.cs`: a part with a renamed clamp module (`ModuleRestockLaunchClamp` with the tower
  transforms) is a clamp, as the stock one is (`Both_clamp_module_names_are_recognised`, one more `InlineData`, a `test.clampRenamed` part).
- `docs/plans/1840-restock-models.md`: this doc.
