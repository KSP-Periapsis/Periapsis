# 1844: ReStock's launch clamp in flight, the depth-mask NRE, the fairing that "did not deploy"

**Status:** on branch `1844-restock-flight` (based on `1840-restock-models`). Committed on the branch, not pushed, not merged.
**Outcome:** the clamp fix is real and measured: with the full mod set a Kerbal X sat on the pad for 30 s with its stage fired (altitude 13.7 m,
part count 73 to 73); after the fix it lifts off (4,029 m at 30 s, part count 73 to 70, the same count the stock reference run drops to). The
depth-mask NRE is the mod's own editor path, not the stand-in: left as it is, recorded as a known bug. The fairing failure on `KSP-modtest` is
the install: it has no `PartDatabase.cfg`, so the sim has no drag cubes and the check's view of the deploy is empty; the sim deploys the fairing.

## Question

1. With ReStock's clamp counted as a clamp (plan 1840), do our tower drive and ReStock's `LateUpdate` fight in flight, do the towers reach the
   ground, and do the clamps release on staging?
2. What is the `ModuleRestockDepthMask.UpdateAllMaterials` NRE (21 in 1840's run) and which part and null does it come from?
3. Why does the fairing "not deploy in 40 stage presses" on `KSP-modtest` (no `-mods`, native host off) when the stock reference deploys?

## 1. Clamps in flight: the release was missing (fixed)

Measured with `-harness launch` and `-harness pad-idle`, Kerbal X (`Ships/VAB/Kerbal X.craft`), the full mod set of the brief,
`PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, a fresh `-saves`.

| run | altitude at 30 s | stage | part count | note |
|---|---|---|---|---|
| stock reference install, no mods | 3,886.9 m, 264.7 m/s up | 7 to 6 | 73 to 70 | the baseline |
| full mod set, plan 1840 code | **13.7 m, 0 m/s** | 7 to 6 | **73 to 73** | held on the pad through the stage |
| full mod set, this plan | **4,029.3 m**, 279 m/s (picture) | 7 to 6 | **73 to 70** | lifts off |
| full mod set, plan 1840 code, `pad-idle` | 13.70 m at both ends | | 73 | the three clamps unfolded, feet within 0.1 m of the surface |

Cause: `LaunchClampData` (what holds the craft: `IsClampAttached`, the hold's clamp names) recognises ReStock's renamed launch clamp by its
tower transforms (plan 1840). `PartStagingEligibility` (what a stage releases: the decoupler flags) resolved the module name only through
`ModuleFamilies`, and ReStock's name is not a family alias (plan 1728 removed the mod aliases), so the clamp was held but never a stage action.
The craft stayed pinned to the pad for as long as a clamp was attached, and the clamp never left.

Fix: `LaunchClampData.IsClampModuleNode(node)` is the one rule (a clamp name, or both tower transforms), used by the clamp reader and by
`PartStagingEligibility.FlagsOf` (decoupler, staged decoupler, stage action) and `IsActionGroupCandidate`. A stock clamp is unchanged.

Fight between the tower drive and ReStock's `LateUpdate`: ReStock's `LateUpdate` (it runs under the native host, `EngineRuntime`) writes its
anchor and yoke every frame from its own `height`; our `LaunchClampNodes.Unfold` writes the truss only when the craft's up changes. Both ends
of the tower are measured within tolerance in `pad-idle` and nothing drifts (altitude 13.6994 at both ends of 10 s). **Not measured:** the
frame-to-frame jitter (the harness reports end states, not a per-frame trace), and a close-up of a tower at release (no picture taken for this
plan). The launch picture shows the craft off the pad at 4 km, not the clamp.

No `ModuleRestockLaunchClamp` exception in any of the three full-mod logs (grep: 0 lines). TweakScale's exceptions are present (see known bugs).

## 2. `ModuleRestockDepthMask.UpdateAllMaterials` NRE (not a stand-in fault; left)

A temporary probe at `NativeWorld`'s `OnStart` call (reverted) caught the NRE and read the module's fields by reflection. The `editor-stack`
run with the full mod set gives 32 throws in this run (plan 1840 counted 21; the count follows the sepMotor1 parts in the editor):

- part `sepMotor1`, module `Restock.ModuleRestockDepthMask`, scene editor, every throw;
- `maskTransformObjects`, `bodyTransformObject` and `depthShader` are null; `maskTransform`, `bodyTransform`, `shaderName` are set;
- the stack: `ModuleRestockDepthMask.UpdateAllMaterials()` from `OnStart`.

The mod's source (public ReStock, `Source/Restock/ModuleRestockDepthMask.cs`, read for the call sites): `OnLoad` returns at once when the scene
is the editor, so the three fields are set only in flight, and `OnStart` dereferences `bodyTransformObject` on its first line. The stand-in runs
the same code path, so the throw is the mod's in the editor (where the original would take the same path), and `Runtime.Guard` contains it. In
flight `OnLoad` runs and the throw does not occur. No change made. Recorded in `docs/plans/known-bugs.md`.

## 3. The fairing that did not deploy (the install, not the sim)

`-harness editor-stack` on `KSP-modtest` with no `-mods` and the native host off, `PERIAPSIS_STACK_ONLY="Ariane 5"`. A probe at each stage press
(reverted) recorded the stage counter and the fairing's readouts:

| press | stage counter before | fairing (stage 1) activated | `FairingReadouts` |
|---|---|---|---|
| 1 | 3 | no | empty |
| 2 | 2 | no | empty |
| 3 | 1 | no | empty |
| 4 | 0 | **yes** | empty |

The sim activates the fairing when its stage fires (press 4 is the one that fires stage 1), so the deploy is in the sim. The readouts stay empty:
`FairingReadouts` needs the fairing's own drag cube, and the probe found `DragCubeSet` has no entry for `fairingSize2`. The cause: the
`KSP-modtest` install root has no `PartDatabase.cfg` (the reference install has one), and `BootstrapData` logs "PartDatabase.cfg not loaded ...
most parts will have no drag data". The check reads the deploy through `FairingReadouts`, so it fails on that install.

Fix in our code: none to the sim. `EditorCheck.Stack`'s failure message now names the stage and the number of readouts, and the comment says what
the readouts need. Open: the check on an install with `PartDatabase.cfg` was not run in this plan (recorded in known bugs).

## Changes

- `data/Parts/LaunchClampData.cs`: `IsClampModuleNode(ConfigNode)`, the one clamp rule; `TryReadPart` uses it.
- `sim/Presentation/PartCatalogue/PartStagingEligibility.cs`: a clamp node is a decoupler and a stage action (staged or not as its `stagingEnabled` says), in `FlagsOf` and `IsActionGroupCandidate`.
- `tests/Periapsis.Sim.Tests/PartStagingEligibilityTests.cs`: a renamed clamp stages like the stock one; with `stagingEnabled = False` it is not staged by default.
- `godot/Scripts/Harness/Editor/EditorCheck.Stack.cs`: the fairing failure message.
- `docs/plans/known-bugs.md`: four open entries (TweakScale NREs and its dialog, the DepthMask editor NRE, the `KSP-modtest` `PartDatabase.cfg`).
- `docs/plans/1844-restock-flight.md`: this doc.

## Verification

- Quick tier with `PERIAPSIS_KSP_INSTALL` set: `Periapsis.Data.Tests` 1335 passed, `Periapsis.ModHost.Native.Tests` 138 passed,
  `Periapsis.Sim.Tests` 6191 passed, 1 skipped, 0 failed (three `Passed!` lines).
- `godot/Periapsis.Godot.csproj` builds with 0 warnings and 0 errors.
- Harness: `launch` (full mods, before and after), `pad-idle` (full mods, before the fix), `editor-stack` (full mods; `PERIAPSIS_STACK_ONLY` run on
  `KSP-modtest` for the fairing). Every run `--max-fps 30`, `--audio-driver Dummy`, a fresh `-saves`, temp under `C:\tmp\p1844-*`, foreground.
- The `editor-stack` full-mod run still fails the same checks as plan 1840 (the stacked-part gaps, the fairing heights); not changed here.
