# Plan 1758: KAS on the native layer, step 1 (the pad) and the bridge to the flight

**Status:** step 1 merged on branch `mod-kas-5` (owner's request, 2026-11-18, follow-up to `1751`, `1754`, `1755`). The nine runtime exceptions
that remain are all in the telescopic pipe: a recorded open gap, not a finished step. Step 2 (the bridge to `VesselLinks`) and step 3 (the harness screenshot) are not started.

## Problem

KAS 1.12 parts set up on the native layer threw on the pad: 35 `NullReferenceException`s and 13 `InvalidOperationException`s wrapping them in one
50-tick run (`1751`, Outcome round 2). The cause of the first group was not identified there (no PDB).

## Step 1: what was found and fixed

Method: the IL member references of `KAS.AbstractLinkPeer.InitModuleSettings` were read from the DLL's metadata (names only, by a probe test
removed at the merge). Its first stand-in reads were `KASAPI.AttachNodesUtils` (null) and `Part.FindAttachNode`
(no nodes). Each was then checked on a live part.

| Cause | Fix | Exceptions removed |
|---|---|---|
| `KASAPI.AttachNodesUtils` is null until `KASAPILauncher` (an `Instantly` addon) runs; the test started only the main-menu addons | the fixture starts the instant addons first, as `NativeModuleProvider` does | about 20 (the `AbstractLinkPeer.InitModuleSettings` chain) |
| `NativePartHost.Create` built no config attach nodes, so `top` was missing | `EnsureConfigAttachNodes` (plan 1713, made `internal`) runs in `Create` before the modules load | the `FindAttachNode` nulls |
| `AttachNode` stand-in lacked `attachedPartId`, `icon`, `nodeTransform`, `DestroyNodeIcon` (members KAS's DLL references, census) | added (`StockModules.cs`) | 3 `MissingFieldException`s, then the `icon` ones |
| `UnityEngine.SceneManagement.Scene`, `LoadSceneMode`, `SceneManager` missing | new `Stubs/UnityEngine.CoreModule/SceneManagement.cs` | the `TypeLoadException` in `KSPDev.GUIUtils.UISoundPlayer` |
| `UIMasterController.IsUIShowing`, `Event.KeyboardEvent`, `Part.isVesselEVA`, `Transform.lossyScale` missing | added as stand-ins with the value the host has (no UI shown, no key held, no EVA, world scale from the local scales) | about 100 per 50 ticks (`KASLinkResourceConnector.OnGUI` each frame) |
| `GameDatabase.GetModelPrefab("KAS/Models/Joint/model")` not in the 1.12 zip | a missing `Joint/model` url is an empty object with the children `Joint` and `PivotAxle` (the names KAS's `MakeJointModel` looks up; logged once, no mesh). Other missing models stay null | the `MakeJointModel` nulls |

Tests (`KasFromDllTests`):

- `Kas_craft_on_the_pad_raises_no_exceptions` builds the KAS parts as a craft through `NativeModuleProvider` and `FlightSessionBootstrap`
  (the game's own path, with the model hook set), steps 50 ticks, and asserts zero exceptions outside the telescopic pipe.
- `Kas_parts_tick_on_the_pad_without_logged_exceptions` (parts built directly, no part model) asserts the same filter.
- The print-only probes (the stand-in state, the piston and TJ1 trees, the IL literals) were removed at the merge; the census test stays.

Result on the reference install plus KAS 1.12 (`C:/tmp/kas6-install`): the craft run has **9 exceptions, all in
`KASRendererTelescopicPipe`** (the three telescopic-pipe parts TJ1, TJ2, TB60: `InitModuleSettings` and `UpdateLinkLengthAndOrientation`).
Everything else is gone. The `[Error]` lines (KSPDev's "Compound type ... has no persistent fields", "The prefab doesn't have enough modules")
are logged, not thrown, and are not in the assertion.

## Known gap: the telescopic pipe

`InitModuleSettings` calls `Hierarchy.FindTransformByPath` and `FindTransformInChildren` for the names `plugNode/srcPartJoint`,
`srcStrutJoint` and `tgtStrutJoint` (the string literals of the DLL). The part models (`Parts/TJ1/model.mu`) hold `plugNode` but none of the
three strut nodes, and the stand-in's part model has no such children. So the lookup returns null and the next `.gameObject` throws. Which code
is meant to create those nodes (KAS's joint instantiation, or the attach-node utility the stand-in provides) was not found in this round. The
joint model files that do exist (`RigidJoint`, `HingeJoint`, `Piston`) hold `PivotAxle`, `Joint` and `Piston`, which matches `MakeJointModel`
and the piston prefab, not the strut nodes. Not fixed: a stand-in that invents those nodes would hide what KAS builds, so the gap stays logged.

## Step 2: not done

Needed, in this order, once step 1 is zero: (a) map each stand-in `Part` to its sim part id and vessel (`Pid`) when the host builds it
(`NativePartHost.Create` has the flight id and the vessel); (b) in `Joints.cs`, a `FixedJoint`/`SpringJoint`/`ConfigurableJoint` whose
`connectedBody` belongs to another vessel calls `DemoFreePlaySession.LinkVessels` (rigid for a fixed joint, rope for a spring or a configurable
joint with a linear limit), `RemoveVesselLink` on destroy, and a limit change sets the rest length; a same-vessel joint is left to the strut
path (not mapped, see `1754`). The link set-up that makes KAS create a winch joint to a second craft was not run: no test in the repo has it.

## Step 3: not done

No flight with a KAS cable was run. The double-precision editor exists at `<godot-build>/godot/bin/`.

## Checks

- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter KasFromDllTests` with `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL`
  set to the KAS copy (`C:/tmp/kas6-install`): 4 passed, 0 warnings.
- Quick tier on the solution: see the hand-back.
