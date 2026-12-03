# Plan 1762: a KAS winch cable to a port on a second craft (the KAS API, the flight, the harness)

**Status:** done on branch `mod-kas-8` (owner's request, 2026-11-18, follows `1760`). Step 1 (the install-backed link test) and step 2 (the harness flight
and its picture) are done. The cable is not drawn in the picture: recorded as a gap below. Not yet on `experimental-native-modssupport`.

## Goal

Link a KAS winch on one craft to a KAS cable port on another craft that stands a few metres away on the ground, through KAS's own API, and check
three things in the flight: one session vessel link appears; reel-out and reel-in change its rest length; the break removes it. Then one harness
picture of the two craft linked.

## Port used

The brief named `KAS_CPort1`. KAS 1.12 has no such part. The part that takes a winch's cable is `KAS.JS1` (`KAS_JS1`): its `KASLinkTargetBase`
module with `linkType = MdCable` (attach node `top`). The winch is `KAS.W1` (`KAS_W1`, `KASLinkWinch`, `linkType = MdCable`). `KAS.PortPylon` (a hose
port, `MdHose`) is refused by KAS's `CheckCanLinkTo`: checked, not assumed.

## What was built

- **KAS API read from its signatures** (`docs/analysis-tools/modsigs` on `KAS-API-v2.dll`, names and signatures only):
  `ILinkSource.LinkToTarget(LinkActorType, ILinkTarget)`, `CheckCanLinkTo`, `BreakCurrentLink(LinkActorType)`, `IWinchControl.ReleaseCable/StretchCable`,
  `currentCableLength`. The call goes by reflection on the stand-in's module objects.
- **Test** `KasFromDllTests.Kas_winch_links_to_a_port_on_a_second_craft_on_the_ground` (install-backed, `PERIAPSIS_MOD_CORPUS` and
  `PERIAPSIS_KSP_INSTALL` at the KAS copy). Craft A: `probeCoreCube` and `KAS_W1`, on the pad. Craft B: `probeCoreCube` and `KAS_JS1`, about 4 m east,
  raised by the controlled craft's aft clearance and landed with `World.SetLandedBodyFixed` (an uncontrolled craft left on rails comes down through the
  air and is lost as debris; see the Outcome). Craft B is added by the session's own loader, `TryAddCraftFromFile`, through reflection: no product change.
- **Provider accessors** (`modhost/Runtime/NativeModuleProvider.VesselLinks.cs`): `FlightPartsOfVessels()` and `FlightModules(moduleClass)`, read-only
  copies of the flight parts the provider holds (by vessel key), so a harness or a test can reach a module.
- **Harness scenario `kas-cable`** (`godot/Scripts/Harness/Flight/KasCableCheck.cs`, wired in `Harness.cs` and `Boot.cs`): at 1 s the port craft is
  added beside the controlled one; at 2 s the winch is linked to the cable port through `LinkToTarget`; at 4 s one picture (`kas-cable.png`), then the run
  ends. Run with `-mods KAS` (the head's mod set; without it the winch is not in the craft).
- **Stand-ins for what KAS calls** (`modhost/Stubs`, each marked plan 1762): `EVAConstructionModeController` (`Instance`, `IsOpen`);
  `Part.SetHighlightType`, `HighlightRenderer` (get/set), `RecurseHighlight`, `ResetModelRenderersCache`, `attachJoint`, `CreateAttachJoint`;
  `PartJoint.Child`, `Parent`, `joints`, `DestroyJoint`, `Create`; `Material.EnableKeyword`, `DisableKeyword`; `GameObject.CreatePrimitive` now carries a
  `MeshFilter` and `MeshRenderer`; `Time.inFixedTimeStep`; `Physics.IgnoreCollision` (no-op); `Rigidbody.centerOfMass`; `Transform.IsChildOf`.
  The no-op ones are kept as no-ops and marked [H]: nothing is drawn or collided through the stand-in.

## Outcome

- **Test** (`KasFromDllTests`, install-backed, KAS 1.12 copy `C:\tmp\kas8-install`): 5 passed (4 existing, 1 new). The link:
  `LinkToTarget` returned True; one session link; rest length 4.220 m (the separation). `ReleaseCable`, 60 ticks: rest 50.000 m (the cable's maximum,
  reached within 1.2 s: KAS's release lets the cable out to full length). `StretchCable`, 60 ticks: rest back to 4.220 m. `BreakCurrentLink`: 0 session
  links. Assertions on all of these are in the test.
- **Harness** `-harness kas-cable -mods KAS -site pad -craft kas-winch.craft` with `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=KAS`
  (`run3`): `LinkToTarget returned True`; at the picture the session holds 1 link; 2 vessels. `kas-cable.png` (HUD off, `PERIAPSIS_SITE_CLOSE=1`):
  the two craft show as two small shapes near the middle of the deck; the frame is the pad, not a close view of the craft. **No cable is drawn between them.**
- **Gap (recorded): the cable is not drawn.** The KAS pipe and cable renderers are stand-ins (`KASRendererPipe` builds its meshes through
  `KSPDev.ModelUtils`, which the stand-in does not draw); the head draws parts from its own models, not from the stand-in meshes. The link itself is
  in the flight (the session holds it and the rest length follows the reel). A cable picture needs the renderer's geometry carried to the head: not done.
- **Logged runtime exceptions** in the test: 3, all `MissingMethodException: FlightGlobals.getGeeForceAtPosition`, raised by KAS when the link breaks.
  Not stubbed in this plan (the test reports the count, does not assert it).
- **Found on the way:** a non-primary craft placed on the ground with `TryAddCraftFromFile` alone is treated as rails: it comes down through the
  atmosphere and is destroyed ("came down through the atmosphere while unattended"). `SetLandedBodyFixed` lands it, as the session lands its own pieces.
  A craft that starts in the ground is landed as debris and destroyed the same way.
- **Warnings:** the Godot head builds with 0 warnings. The quick-tier run is in the hand-back.

## Not done

- The cable picture (see the gap above).
- Step 4c of `1760` as a flight with the winch pulling a craft by its cable (only the rest length was checked, not the pull).
