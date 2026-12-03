# 1638: modhost native DLL layer, slice 24 (the 16-mod editor run's exceptions located and fixed; a flight with the mods together; base-type census)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1638-modhost-slice24`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1638-modhost-slice24-task.md`. **Builds on:** plan 1636 ("Not done").

## Goal
1. The 16-mod editor run's mod exceptions: full traces for the first of each type and site, grouped by mod and site, the gaps behind them fixed;
   B9 146 of 148 placed, Firespitter 81 of 83, DMagic 13 placeholders explained or fixed. 2. A flight run with ReStock and the other mods loaded.
3. Census: a call through a base type the stand-in does not derive from. (Goals 3 and 4 of the brief, the career progress in the head and RPM screen
output, were moved to plan 1639 by the coordinator mid-slice; nothing of them is in this change.)

## Provenance (unchanged from 1636)
Mod DLL metadata (member and string tokens of the mods' own IL, read through reflection: which members a method uses, which literals it names, never a
method body as source), exception stack frames of the mods' own code as the runtime reports them, the mods' own config files, the engine vendor's
public script reference. No original or engine-vendor assembly was opened; no decompiled source was read.

## Design and findings
- **Grouping [C].** `ModLogDigest` keys every exception by its type, its first frame and the first frame in a mod's own assembly (an assembly that is
  neither the runtime's, ours nor a stand-in's), with the member the mod's method referenced just before the throw (`NativeLoadCensus.MemberBefore`).
  The provider says whether a line is the first of its group (`LogLineIsFirstOfGroup`); the head then prints the whole trace, else the first line.
  A mod's own error message (no exception) is counted (`ErrorLines`), not grouped. `editor-part-mods` writes `modLogLines`, `modErrorLines` and
  `modLogGroups`.
- **The 2,356 lines did not reproduce in the harness [C: measured].** The same scenario on the same copy logged 9 mod exceptions before any fix
  (DMagic only), not 2,356. The editor harness picks each part into a fresh draft; the editor ship the layer is given changes as rarely as the
  scene host supplies it. [H] Plan 1636's count came from a run in which the layer's editor ship was given every part (or from a state of the branch
  before 1636's last layer change). To measure the gaps independently of the head, `ModSetEditorTests` gives every part of the 16 folders to the
  layer's editor ship, alone and under a pod, with three frames each: **4,823 exception lines in 358 groups** before the fixes (the big groups below),
  the same kinds the brief named (null references, index out of range, "cannot create an instance of an interface", the Firespitter `Awake` access).
- **SmokeScreen, 3,828 null references [C].** Its every-scene emitter manager updated emitters in the editor, against the settings its flight-only addon
  makes. The emitters were made by an engine stand-in's first effect event. Effects now play in a flight only (`Part.Effect`) [P: no plume or smoke in
  the editor].
- **B9PartSwitch, 272 out-of-range + 104 interface instances [C].** The prefab copy (`SerializedCopy`) made each list item as the list's declared
  type; B9's subtype lists are typed by an interface, so the copy threw and the module was left with no subtypes (then `CurrentSubtype` and
  `EnsureAtLeastOneUnrestrictedSubtype` indexed an empty list; its "no unrestricted subtype" error lines went too). An item declared as an interface or
  abstract class is now made as the value's own type [H: the engine's serializer skips such fields; copying keeps the mod's data].
- **Firespitter, 46 + 3 [C].** (a) Older parts name their model with the legacy `mesh` key and no MODEL node; the layer built no model for them, so
  every transform lookup by name came back empty (thrust transform, propeller blades, mesh switch). `ModelRoots` now falls back to the shared
  `PartModelPathResolver` rule the heads draw with. (b) The engine stand-in lacked the event `Activate` (`Shutdown` too) and the fields `fuelFlowGui`,
  `realIsp`, `finalThrust`, `status`, `statusL2` that its menu cleaner hides by name [C: the names, from the misses the layer reports]; added, not shown
  in our part windows [H]. (c) `FSgroundParticles.Awake` calls the module base's `Awake`: it is protected now (it was private: a method access error).
- **DMagic, 30 index out of range; 13 placeholders [C].** All on the 13 parts in `DMagicOrbitalScience/UniversalStorage/`, whose MODEL urls point into
  another mod's folder that the copy lacks (no `:NEEDS` gate). Their science modules find no animation on the missing model. A catalogue question on
  main's side: backlog `part-model-in-absent-mod.md`. The harness counts such parts as `MissingDependency` instead of failing; the layer test leaves
  them out.
- **B9 146 of 148, Firespitter 81 of 83 placed [C].** The four are compound parts (`module = CompoundPart`, struts): a pick on an empty draft holds a
  strut until it has a part to start on (plan 336), as designed. The harness counts them as `CompoundNotRoot`.
- **Flight (goal 2).** `-harness launch` with the stock Kerbal X on the 16-mod copy (ReStock, ReStockPlus, B9, SmokeScreen, SystemHeat, ... loaded):
  30 s from the pad, staged once (73 to 70 parts), 3,898 m at 266 m/s, **0 mod exception lines**. Four Godot errors from main's
  `LaunchClampNodes.MeasureMeshLength` (a global transform read before the node is in the tree): backlog `restock-clamp-measure-outside-tree.md`.
- **Census (goal 5) [C].** The IL scan's base-use check (plan 1634, calls into core-library types) now covers calls into a game-side type made on a
  value of another game-side type: the mod's compiler saw the receiver derive from the declaring type. 179 new references; 2 missing, both real:
  `PartLoader : base LoadingSystem` (ModuleManager) and `ROC : base UnityEngine.Component` (SCANsat). `PartLoader` is a `LoadingSystem` now and
  `ROC` a behaviour. The plan-1636 `GameDatabase` case would have shown as the same kind of line [P: its stand-in already derives, so it cannot be
  re-measured without reverting it].

## Outcome (2026-11-13)
- **Layer, 16 mods, every part through the editor ship (`ModSetEditorTests`):** 4,823 exception lines in 358 groups to **0** (403 parts; 13 left out
  as above). By group, before: SmokeScreen 3,828 null references; B9 272 out of range and 104 interface instances; DMagic 30 out of range (absent
  model); Firespitter 46 null/out of range and 3 method access; the rest single-part B9 error messages.
- **Harness `editor-part-mods`, 16 folders:** before 9 mod exception lines (DMagic), 3 failed checks; after **7** (DMagic `OnStart`, all on the absent-model
  parts), `modErrorLines` 0, **passed** (416 parts: B9 146 placed + 2 compound held, Firespitter 81 + 2, DMagic 13 missing dependency).
- **Harness `launch`, Kerbal X, 16-mod copy:** 0 mod exception lines; 4 head errors (backlog).
- **Census:** 27 of 27 DLLs load; game refs 12,327 of 12,373 to **12,506 of 12,552** (179 new base-use references, 177 present at
  first, 179 after the two fixes); distinct missing 46 to 48 with the new check, back to **46**; types 3,342 of 3,348 and methods 21,349 of 21,658 unchanged.
- **Tests.** Modhost with the corpus **99 of 99** (new `ModSetEditorTests`). Quick tier: ModHost **35 of 35**, Data **1,329 of 1,329**, Sim
  **6,067 of 6,068** (1 skipped). Builds `--no-incremental`: sln and Godot **0 warnings, 0 errors**.

| DLL | binds whole | runs, 0 exceptions |
|---|---|---|
| 0Harmony | stood in for (prefixes at stand-in patch points only) | n/a |
| HarmonyInstallChecker | yes | yes (16-mod editor run and layer test) |
| B9AnimationModules, B9PartSwitch | yes | **yes, every B9 part through the editor ship (new)** |
| CC_RemoteTech, KerKonConConExt, MechJebRPM, SCANmechjeb, KSPSteamCtrlr | as slice 22 | n/a |
| ContractConfigurator | yes | yes (6 contracts offered, plan 1636) |
| DeployableEngines, DynamicBatteryStorage, ModuleManager, NearFuture x4, SCANsat x2, SystemHeat, KerbalActuators | yes | yes (tests) |
| DMagic | yes | yes except the 13 parts whose model is in an absent mod |
| Firespitter | yes | **yes, every part incl. the legacy-mesh ones (new)** |
| SmokeScreen | yes | **yes, quiet in the editor (new)**; flight effects as plan 1631 |
| RasterPropMonitor | yes | props in an internal space (plan 1636); screens: plan 1639 |
| NFPropUtils | yes | loaded in the 16-mod runs, 0 exceptions |
| Restock | yes | **editor and flight with all 16 mods, 0 exceptions (new)** |

## Not done (next slice)
- Goals 3 and 4 of this slice's brief are plan 1639's.
- Found on the way, for 1639: RasterPropMonitor fills its `SYSR_` names in an instance `ModuleManagerPostLoad` (a coroutine) that the layer does not
  call (it calls the static form only), and its screens update only while the viewer is in the pod (camera in IVA with a crew member there).
- The two main-side backlog notes above.
