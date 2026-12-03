# 1639: modhost native DLL layer, slice 25 (career for mods: contract packs unlock in a played game; RasterPropMonitor reaches the pod)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1639-modhost-slice25`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1639-modhost-slice25-task.md`. **Builds on:** plan 1636 ("Not done"). Ran beside plan 1638 (slice 24).

## Goal
1. The head tells the layer our career (mode, funds, reputation, science, world firsts) when a scene starts and when it changes, so Contract
   Configurator's tiers unlock in a played game; its offers are listed where the player sees them. 2. RasterPropMonitor: a powered cockpit, its `SYSR_*`
   variables, a first screen frame, the screen drawn in the IVA view. 3. Next mods if time remains.

## Provenance (unchanged from 1636)
Mod DLL metadata (member, type and string tokens of the mods' own IL, read through reflection; new `NativeLoadCensus.MembersUsed` lists a method's
tokens in IL order, never its body as source), the mods' own config files, the patcher's and engine vendor's public documentation. No original or
engine-vendor assembly was opened; no decompiled source was read.

## Design and findings
- **Career API.** `IExternalModuleProvider.SupplyCareer(ExternalCareer)` (mode as career or not, funds, reputation, science, world firsts as
  (body, node, manned)) and `OfferedContracts()`. `ExternalCareer.FromMilestones` maps our contract engine's keys (`Orbit:<body>`, `Flyby:`, `Land:`,
  `Splash:`) to the progress tree's `orbit`, `flyBy`, `landing`, `splashdown`; launch and space are not per body and are left out [P: the tree's other
  top-level nodes are not read by the corpus' contract pack]. The head's `ExternalSceneHost.CareerSource` supplies it before the provider enters a scene
  and then whenever its signature changes (looked at twice a second) [H: twice a second is enough for a career that changes on events].
- **Why tiers unlock at once.** A world first newly marked fires `GameEvents.OnProgressReached`; Contract Configurator's pre-loader resets its
  generation back-off on it [C: its `OnProgressReached` listener calls `ResetGenerationFailure`, token walk]. Without it a tier unlocked mid-game waited
  for the back-off.
- **Where the offers come from.** The pack's offers live in its pre-loader's own list until accepted (plan 1636). The provider reads the contract system's
  offered contracts plus every contract a mod made and still holds in the offered state (`Contract.PeriapsisMade`, weak references) [P: generic for any
  pack that keeps offers outside the contract system]. The space centre's mod layer lists them (`ModContracts`, prestige stars and title, bottom right;
  one new text key `#PERI_mods_offered_contracts` in seven languages). Merging them into our own mission control (accept, track) is not done.
- **`ContractSystem` was not an engine object [C].** The mod null-checks `ContractSystem.Instance` through the engine object's `op_Equality`; the stand-in
  was a plain class, so that call read a field the object did not have. Result: its current-contract count read 0 or 6 at random, and the pre-loader's
  group limit never held (301 offers in 2 of 4 runs, 6 in the others). Now a scenario module: 4 of 4 runs at 6, the harness game at the group's limit 10.
  This is the census blind spot plan 1636 named (a base type the stand-in does not derive from); slice 24 owns the general census check.
- **RasterPropMonitor's resource names [C].** Its loader fills the `SYSR_*` table from the resource library in an *instance* `ModuleManagerPostLoad`
  that returns a routine; the layer called only the static form. Now every live mod addon's public parameterless instance post-load is called and a
  returned routine is started [P: the patcher's documented contract]. 0 to 183 system resources known; the "Unrecognized variable SYSR_..." errors are gone.
- **Power and the pod.** A vessel the host does not mirror sums its parts' own resources (the test cockpit carries 100 electric charge [H: amount]); every
  part joins its vessel's one crossfeed set (`Vessel.PeriapsisJoinCrossfeed`: the vessel computer marks the active stage through `crossfeedPartSet` and
  threw on null); `NativeModuleProvider.EnterIva(part)` sets the camera to IVA with a crew member in that part and an internal camera
  (`CameraManager.PeriapsisSetIva`) [C: its update check reads exactly those; `UserIsInPod` now true].
- **Why no first frame yet [C: measured].** The screens still read as depleted: the electric-charge variable stays 0 because the mod's vessel computer
  throws in its vessel-data fetch (a null reference after its attitude step) on the test's hand-made vessel, so its resource loop never completes. The head
  path (a mirrored vessel in a real flight) was not run. Recording the render texture and drawing it in the IVA view therefore did not start (Not done).

## Outcome (2026-11-13)
- **Contract Configurator in a played career game** (harness `editor-part-mods -mods-career`, `000_Harmony,ContractConfigurator,SCANsat`): career supplied 1
  time at scene start, **0 offers before the home orbit**; the orbit milestone reached, career supplied again, **10 offers** (the pack group's
  `maxSimultaneous` 10), 10 of 10 listed in the space centre (`hub-mod-contracts.png`), titles filled, passed, 0 exception lines in the log.
- **Test `ContractConfiguratorTests`:** 0 offered before the orbit, 6 after through `SupplyCareer`, provider offers = pre-loader's 6, 0 exceptions; stable in
  4 of 4 runs (was 6 or 301).
- **Test `RasterPropMonitorTests`:** 183 system resources known (was 0), user in pod true, 77 props, 261 modules, 8 screens, 0 exceptions; screen still
  depleted, no first frame.
- **Tests / builds** (after rebasing on slice 24): quick tier ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,067 of 6,068 + 1 skipped** on a
  rerun (the first run had 1 Sim failure that did not repeat; no Sim logic changed here). `--no-incremental`: sln and Godot **0 warnings, 0 errors**.
  Modhost with the corpus: the targeted `ContractConfiguratorTests` and `RasterPropMonitorTests` pass; the whole project did not finish in 25 minutes
  and two census tests fail because **the corpus changed during this slice** (20 new DLLs at 19:51 to 19:53: MechJeb2, KerbalEngineer, ToolbarControl,
  ClickThroughBlocker, TriggerTech, ...; 27 to 47 DLLs; `RestrictedBinaryFormatTests` expects 27, `ModLoadCensusTests` finds 17 unbound) [C: file times].
  Those are the next slice's first job; not caused by this change [P: not rerun on the old corpus].

| DLL | binds whole | runs, 0 exceptions |
|---|---|---|
| 0Harmony | stood in for | n/a |
| ContractConfigurator | yes | **yes: offers in a played career game, unlocked by our milestones (new)** |
| RasterPropMonitor | yes | props in an internal space; resource names and pod state now; no first frame |
| others | as plan 1636 / 1638 | as plan 1636 / 1638 |

## Not done (next slice)
- RasterPropMonitor: its vessel computer's vessel-data fetch on a mirrored flight vessel (run the head's flight with the B9 M27 and `EnterIva` from the
  IVA view), then the first frame, the screen's text/pixels and drawing it in the IVA view. The head does not yet call `EnterIva` (no interface member).
- Accepting a mod's offered contract from our mission control.
- Goal 3 (next mods) not started.
