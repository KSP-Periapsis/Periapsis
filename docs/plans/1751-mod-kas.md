# Plan 1751: Kerbal Attachment System (KAS) on the native mod layer

**Status:** partly done on branch `mod-kas` (owner's request, 2026-11-17): the mod loads and its parts' modules instantiate; its joints do not run.

## Problem

KAS (winches, struts, pipes; a popular mod) was not in the test copy. Its parts had no behaviour: every KAS module is an unsupported module
on the modern native layer (`docs/42`, `docs/43`).

## What was installed

| Item | Value |
|---|---|
| Mod | Kerbal Attachment System (KAS), `GameData/KAS` |
| Version | 1.12 (`KAS.version` 1.12.8285, build 34332), for KSP 1.12 (`KSP_VERSION` 1.11.0 to 1.99.99) |
| Source | GitHub release `ihsoft/KAS` tag `1.12`, asset `KAS_v1.12.zip` (`https://github.com/ihsoft/KAS/releases/download/1.12/KAS_v1.12.zip`) |
| Size | 3,223,599 bytes; SHA-256 `364afce908d952be3db7e311e2f78ddcef98b06b4a4a4789fe344b64edd95eb6` |
| Bundled dependencies | KSPDev Utils 2.7 (`KAS/Plugins/KSPDev_Utils.2.7.dll`), Community Category Kit 0.1.0.112 (`GameData/CommunityCategoryKit`), ModuleManager 4.2.2 (`GameData/ModuleManager.4.2.2.dll`) |
| Not chosen | CKAN's `KAS-0.4.10.ckan` (for KSP 0.90, a 2016-era build): the release above is the current one. The CurseForge file the CKAN entry names refuses downloads (HTTP 403). |

The copy is `C:\tmp\mod-kas-install` (a copy of the reference install with the three folders added, nothing else changed); the install is
removed when the branch is done.

## What was built

- **Stand-ins (`modhost/Stubs`)**, all game or engine names the KAS DLL binds to (its census, `modsigs`):
  - `UnityEngine.PhysicsModule`: `FixedJoint`, `SpringJoint`, `JointDrive`, `SoftJointLimit`, `SoftJointLimitSpring`, the members of `Joint` and
    `ConfigurableJoint` KAS calls, `Collider.isTrigger` and `ClosestPoint`. Placeholders: a joint holds what a mod writes and joins nothing.
  - `Assembly-CSharp` (`Attachments.cs`): `IActivateOnDecouple`, `IJointLockState`, `BaseEventDelegate` and the `BaseEvent` constructor a module
    builds in code, `PartModuleList.IndexOf`, `KSPUtil.PrintModuleName`, `GameSettings` translation switches, `GameEvents` events KAS subscribes
    to (`onPartDeCoupleComplete`, `onPartCoupleComplete`, `OnEVAConstructionModePartAttached`, and seven more), `GameDatabase.GetModelPrefab`.
  - `UnityEngine.CoreModule`: `ILogger.LogFormat` (the overload without a context), `Transform.SetPositionAndRotation`.
- **Tests (`modhost/Tests/KasFromDllTests.cs`)**, skipped without `PERIAPSIS_MOD_CORPUS` naming a copy with `GameData/KAS/Plugins`:
  1. the DLLs load with 0 types failing (it was 14 before the interfaces and joint types existed) and all 11 part module classes the parts name register;
  2. the load census of the KAS DLL (its missing stand-in references are printed, not asserted);
  3. the 11 KAS parts (`KAS_W1`, `KAS_TJ1`, ...) get a native part host with their DLL modules on the pad; the logged exceptions are counted and
     printed. This is the known gap below, pinned as "instantiates", not as "no exception".
- **Compatibility (`sim/Docs/ModCompatibilityNotes.cs`, `docs/43`)**: a row for `KAS` (Broken) and one for `CommunityCategoryKit` (Not loaded).
  The table rows were added by hand inside the generated block, from the census of this copy (`tools/ModdingDoc --mods-census`), because
  the generator rewrites the whole table from a full copy of the owner's mods, which this branch does not have. Regenerate with the owner's copy
  (`tools/modding-doc.sh --mods <copy> --write`) before merging to check the other rows did not move.

## Result

- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter KasFromDllTests` with the KAS copy: 3 of 3 pass.
- Load: 0 of the KAS DLLs' types fail; 11 of 11 named part module classes register; 4 addons found.
- Pad: all 11 KAS parts instantiate their DLL modules. About 40 exceptions are logged while they are set up (below).

## Not done (known gap, `docs/plans/known-bugs.md`)

- **Joints.** A KAS strut, pipe or winch cable is a PhysX joint between two bodies, and the native layer has no constraint between bodies (our
  sim steps the vessels itself). A strut does not hold and a winch does not pull. This is the feature of the mod; it needs a joint model in the
  native layer that our sim steps.
- **Attach-node set-up.** `AbstractLinkPeer.InitModuleSettings` and `KASLinkTargetBase`'s state machine throw inside the stand-ins (a
  `NullReferenceException` inlined into the frame; the attach-node path of `Part` is the first suspect, not verified).
- **Telescopic pipe models.** `KASRendererTelescopicPipe.MakeJointModel` gets a null prefab (the mod's own `.mu` joint model is not built).
- **Harness.** Not run: no double-precision Godot editor exists on the machine (it needs a C++ toolchain: the Visual Studio here has no VC
  tools, and `build-engine.ps1` stops at "No valid compilers"). So no editor placement, no flight screenshot, no winch or strut check.
  The claims above are from the native-layer tests only.

## Outcome (round 2, 2026-11-17)

Round 2 was asked to make the struts, pipes and winch join parts. It did not get there; what it measured is below.

- **Checks.** Quick tier run alone: `Periapsis.ModHost.Native.Tests` 65 passed, `Periapsis.Data.Tests` 1311 passed, `Periapsis.Sim.Tests` 6162 passed
  and 1 skipped (the committed compatibility table against a census of a mod copy, skipped without the owner's copy). Godot csproj rebuilt with
  `--no-incremental`: 0 warnings, 0 errors.
- **Exceptions on the pad (`Kas_parts_tick_on_the_pad_without_logged_exceptions`, KAS copy, 11 parts, 50 ticks).** 35 `NullReferenceException`
  logged, plus 13 `InvalidOperationException` from the state machine wrapping the same error, and about 18 `[Error]` lines from KSPDev's
  persistence (`persistedSrcVesselInfo`/`persistedTgtVesselInfo` "has no persistent fields and doesn't implement IConfigNode"). Grouped by place:
  - `AbstractLinkPeer.InitModuleSettings` (about 26 of the 35): the first null is inside the stand-ins, not in the mod's own call sites we can see.
    Not resolved: the DLL has no PDB and no IL tooling is on the machine, so the null field is not identified.
  - `KASLinkTargetBase` / `KASLinkSourceBase` state machine, lambda over `Nullable<T>` (`SetupStateMachine` b__7_1, b__41_1): the same
    unidentified null, raised while entering `Available`.
  - `KASRendererTelescopicPipe.MakeJointModel(null)`: the joint prefab is **not in the copy**. KAS asks for `KAS/Models/Joint/model`; the 1.12 zip
    has `Models/Piston`, `HingeJoint`, `RigidJoint`, `CommonConnector`, `Pylon`, `Port1` and no `Models/Joint`. A stand-in that returned an empty
    object would hide a missing asset, so this stays a logged null until the owner decides (or KAS's own asset is found).
  - `KASRendererTelescopicPipe.UpdateLinkLengthAndOrientation` (3): follows from the null joint model.
  - `Cannot find event: ToggleVesselsDockModeEvent` (3 TJ/TB parts): a `GameEvents` name KAS looks up by string. Its signature is not known
    from here, so it is not stubbed.
  - `The prefab doesn't have enough modules of this type: needed=0` (about 20 `[Error]` lines): logged by the native part host when a KAS part's
    module count differs from the prefab's; not investigated.
  The test asserts only what works (every KAS part gets its DLL modules); it does not assert zero exceptions, because there are some.
- **Joints (the feature the mod is for): not done.** Findings that shape the next step:
  - A strut or pipe between two parts of **one craft** is already rigid in the sim: a craft's parts move as one body, and `JointStressSolver`
    (plan 1618) only computes the loads through the part tree and its struts. A native PhysX joint between two of those parts would add nothing the sim
    does not already hold, so the honest work there is to read KAS's link into the craft's strut list, not to step a joint.
  - A winch cable or a strut between **two craft** has no counterpart in the sim: the only multi-vessel link is the grapple latch
    (`GrappleCapture`, `DockedNames`), which merges the claw and the held part into one vessel. A cable that pulls at a rest length needs a new
    constraint between two vessels' rigid bodies, in the core, with no mod name in it (ADR-019).
  - So the next round is: (1) map KAS's joint to the sim's strut list for same-craft joints; (2) design the cross-vessel cable as a core constraint
    (plan in `docs/plans/backlog/` before code). The fixed-distance and winch tests of the request depend on (2) and are not written.
- **Harness (not run in round 2).** The double-precision Godot editor now exists at `<godot-build>/godot/bin/`, so the
  editor-placement and flight screenshots are possible; they are not taken here because the joint model is what they would show, and that is not built.
