# Plan 1760: KAS joints become flight vessel links (step 2 of 1758) and the cable screenshot (step 3)

**Status:** steps 1 and 2 done in code (the bridge below); step 3 (the cable screenshot) and the KAS winch test (4c) not done. Step 1 of plan 1758 is on
`experimental-native-modssupport` (`c518d1a3`); the nine telescopic-pipe exceptions remain as the recorded gap.

## Goal

A KAS winch (or any stock/mod joint) whose `connectedBody` sits on a part of another vessel becomes one `VesselLink` in the flight, so the cable
pulls the second craft (`DemoFreePlaySession.LinkVessels`). Generic under ADR-019: the core does not name KAS.

## Wiring map (what exists, measured in the code on `c518d1a3`)

- **Part to vessel key.** `NativeModuleProvider.CreatePart` (`modhost/Runtime/NativeModuleProvider.cs` ~l.183-232) receives `ExternalPartRequest`
  with `VesselKey` and `PartId`, and keeps `_flightParts[(VesselKey, PartId)] = (Part, Request)`. That dictionary is the stand-in `Part` to
  (vessel key, sim part id) mapping the bridge needs; no new registry is needed on the native side. Editor parts use `EditorVesselKey` and must be
  ignored.
- **Joint stand-in.** `Joint.connectedBody` is a plain auto-property (`modhost/Stubs/UnityEngine.PhysicsModule/Physics.cs` l.112). `Joint` and its
  subclasses have no hook. The bridge needs a notification on the setter (a static `Joint.Connected` event or a virtual hook in the stand-in), and
  the joint's own `Rigidbody` to reach its `gameObject` and `Part`.
- **Sim side.** `DemoFreePlaySession.LinkVessels(indexA, indexB, kind, restLength)` (`sim/Presentation/DemoFreePlaySession.VesselLinks.cs` l.48) and
  `RemoveVesselLink` take **vessel indexes** into `World.Vessels`, not keys. Nothing in `modhost/` or `godot/` calls them yet (only the sim tests,
  `tests/Periapsis.Sim.Tests/VesselLinkTests.cs`). The sim exposes no pid-to-index lookup for the native layer.
- **No route from the native layer to the session.** `ExternalModules.Provider` (`sim/World/ExternalModules.cs`)
  is the only seam the session gives to the native provider. It has no vessel-link method, so the bridge needs one generic member on that
  interface (for example `Func`-style link requests keyed by vessel key) that the session answers by index lookup.

## Design

1. Sim: add a generic link request to the provider seam (`ExternalModules`): link by vessel key, and unlink by the handle the session returned.
   The session maps key to index (a lookup on `World.Vessels` by `Pid`) and calls `LinkVessels`/`RemoveVesselLink`. Unit tests in `Periapsis.Sim.Tests`.
2. Native: the joint stand-in raises the connect notification. The handler reads both parts through `_flightParts`. Different vessel keys: link
   (`FixedJoint` gives `TetherKind.Rigid`; `SpringJoint` or `ConfigurableJoint` with a linear limit gives `Rope`; rest length = the limit or
   `maxDistance`, else the current distance). Same vessel key: nothing (the strut path, plan 1754). A limit change after connection is a gap: the
   tether's rest length is set once here.
3. Destroy: when the joint's owner part or the connected part is destroyed, or the joint is destroyed, call the unlink with the stored handle.
4. Test, KAS DLLs (`KasFromDllTests`, needs `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to `C:/tmp/kas6-install`): two craft in one
   flight (a KAS winch on one, a part of the second); KAS's own link API creates the winch joint; assert exactly one session link between the two
   vessel ids, and none after the winch is destroyed.

## Blockers found

- The repo has no test that puts two craft in one flight session through `FlightSessionBootstrap` (the Kas craft test builds one craft). The
  second vessel's creation path through the provider must be checked first; it may need a bootstrap option.
- KAS's winch joint set-up (which part it connects and when) was not run in any test (plan 1758, step 2 note). The link API the test calls is not
  identified yet in this round.

## Step 3 (not done)

A harness scenario with two craft joined by a KAS cable, measured through `-harness` with `--max-fps 30`, sun overhead for colour shots, and the PNG
copied to `C:\tmp\kas6-shots`. Depends on step 2.

## Outcome

Built as designed, generic (no mod named in the core):

- **Sim seam.** `IExternalVesselLinks` (`sim/World/ExternalModules.cs`: `Link(keyA, keyB, kind, rest)` returns a handle, `Unlink(handle)`) and
  `IExternalModuleProvider.SupplyVesselLinks`, a default no-op. `DemoFreePlaySession` implements the links explicitly and is given to the provider once
  per provider (`TickExternalModules`). Its pid overloads (`LinkVessels(pidA, pidB, kind, rest)`, `RemoveVesselLink(pidA, pidB)`) sit beside the index
  ones, which are kept. A rest length of zero or less is the distance the pair has when linked.
- **Native bridge** (`modhost/Runtime/NativeModuleProvider.VesselLinks.cs`). `Joint.PeriapsisChanged` (set by the runtime, as `Physics.PeriapsisGround`)
  is raised by the stand-in when `connectedBody`, `linearLimit` or `maxDistance` is set. `RegisterLinkPart` maps each stand-in part to (vessel key, part
  id), from `LinkFlightPart`. `SyncVesselLinks` runs at the head of `Step` and holds, per joint, the link it names: `FixedJoint` a rigid link;
  `SpringJoint` a rope at `maxDistance` (zero: current distance); `ConfigurableJoint` with a linear limit a rope at the limit. A change re-links (the
  old handle is unlinked). A destroyed joint or one whose connection is cleared unlinks. A link refused by the flight is retried each step.
- **Same-vessel joints make no link.** The brief said "strut entry"; no strut list exists in the sim (a craft is one body), so two parts of one craft
  are left to the craft. Recorded as a deliberate reading, not a gap.
- **Checks.** `VesselLinkBridgeTests` (5, native only, recording fake service): fixed joint rigid link and unlink on clear; configurable joint with a
  limit links and relinks on a limit change; spring joint at `maxDistance`, unlinked on destroy; same-craft and unknown-part joints make no link; no
  service, no call. `VesselLinkTests` (2 new, two craft in one `PairSession`): a service link by pid holds the pair to its rest length over 20 steps and
  the handle removes it once; pid links refuse unknown pids and remove by pair in either order.
- **Not done: 4c (KAS winch to port).** KAS 1.12 is installed in the test install (`C:/tmp/kas7-install`); `ILinkSource`, `ILinkTarget`,
  `StartLinking` and `LinkToTarget` are in `KAS-API-v2.dll` and `KAS.dll`. The signatures were not read, and no fixture puts a KAS winch craft and a port
  craft in one session (the Kas tests build one craft, and the pair fixture uses the test catalogue). So no KAS-driven link is measured yet.
- **Not done: step 3 (harness cable scenario).**
- **Not verified in a flight.** The native-to-session path is tested with a fake service on one side and a real session on the other, not end to end.
