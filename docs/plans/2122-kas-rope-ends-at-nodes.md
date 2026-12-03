# 2122: a KAS cable runs between its own end points, and a bare winch's connector hangs on it

## Problem (owner, 2026-11-30, after plan 2120)

1. "The winch seems to start the part inside the winch, in the centre of it, not at the attachment point." Plan 2120 tied the rope to the parts' origins; a short cable pulled the hook's origin into the winch's origin.
2. With nothing attached to the winch, Release then Extend brings out no cable and no connector.

## Diagnosis

- The joint KAS makes (`ConfigurableJoint`, limit = cable length) has its own anchor points: `anchor` on the winch part (its node, 0.034 m from the part's origin here) and `connectedAnchor` on the hook (its link node, 0.238 m from the hook's origin). The rope used neither.
- A winch's first read after Release saw the joint half set up (the limit still the docked 0.068 m, the hook's stand-in not yet in its new vessel, so the anchors read in the wrong frame): a 7 cm rope with the ends in the wrong places pulled the hook 0.3 m at once. Seen in the first two ticks after Release.
- A bare winch: KAS makes its connector a body of its own (`physicalConnectorObj0-...`, a rigidbody joined to the winch by the same distance joint, limit 50 m after Release). The host's rigidbodies are not integrated and the body is no flight part, so it stayed at the winch (0.001 m from it) and was not drawn (a render object is read under a part).

## Change

- `IExternalVesselLinks.Link(..., offsetA, offsetB)` and `VesselLink.OffsetA/B`: the rope's ends are the joint's anchors, from each part's origin in its vessel's assembly frame (`NativeModuleProvider.AnchorOffset`), added to the part's place in `DemoFreePlaySession.LinkAnchorOffset`.
- A new link is made when the joint asks for the same thing in two steps in a row (a held link's length moving with the cable is not new).
- `ExternalVesselState.PartsCentreOfMassAssembly` (the centre of mass of the parts as listed now, for every vessel) places another vessel's stand-in frame (the controlled vessel's own centre of mass, kept for gimbals, lags a split by a step).
- `NativeModuleProvider.StepFreeBodies`: a body that hangs on a part's distance joint and is no flight part falls under gravity, is held by the cable at its limit and rests on the ground plane (the one `CastAtGround` uses); a joint with no limit holds it at its anchor. It is put under its winch's part so its mesh is drawn with the part. Generic (any distance joint to a body that is no part).

## Tests (`modhost/Tests/KasFromDllTests.cs`)

- `Kas_hook_hangs_on_the_cable_rises_and_lowers_with_it_and_docks_at_zero`, now tight: the distance between KAS's two node transforms equals the cable to 0.05 m at 1.5 m, 2.3 m and on the second release; just after Release (2 ticks) and at 0 m the hook is within 0.05 m of the editor's attached pose; at rest on the ground the same place as the first time to 0.05 m.
- `Kas_bare_winch_lets_its_connector_hang_on_the_cable_and_lowers_it`: nothing on the winch: Release, the connector falls 4.12 m to the ground; Retract to 1.5 m: 1.414 m on 1.379 m; Extend to 2.3 m: 2.391 m on 2.356 m (0.1 m allowed: the connector's body origin is 0.035 m from the cable's end); its mesh is drawn under the winch part at the cable's end.
- Without the fix: the bare-winch test fails at "the connector did not fall" (0.00 m, run with the step disabled); the hook test's pose assertion failed at 0.318 m (rope between origins, first-read rope) while the fix was built; with the old 2120 rope the 0.05 m cable assertions were not met (that code gave 0.28 m between the cable's ends and the hook's distance, the tolerance of plan 2120 was 0.35 m).

## Open

- The connector is a point mass at its body's origin; its mesh turns with the body as KAS set it, not with a swing. A cable laid on rough ground is a flat plane (as every mod ground cast).
- The corpus guard fails a run when the owner's game rewrites the FAR settings in the modded copy; that is not a test bug.

## Addendum (owner, 2026-12-01: "the cable appears a bit bulky", a bare winch)

- The bulky object was not the cable (35 mm across, as KAS draws it) but the large grey box at its end: a 1 m cube. KAS builds its bare connector's interaction collider from a primitive cube (`InternalKASModulePhysicalHead_InteractionCollider`, a trigger sphere on it) and puts it on layer 21 (the game's "Part Triggers", which no camera draws). The render read drew every mod-made mesh whatever its layer, with the default grey for a renderer that has no material. plan 2122's own bare-winch test took the cube for "the connector's mesh drawn at the cable's end".
- Fix: `NativeModuleProvider.ReadRenders` skips a renderer on `PartTriggerLayer` (21). The test measures every drawn mod mesh beside a released bare connector (only the cable, 0.035 m by 0.036 m, no object with two extents over 0.1 m) and the connector's head model (the winch's `head` object, 0.15 m across); with the layer test off it fails on "1.00 x 1.00 x 1.00 m". The `kas-cable` harness logs each drawn mesh's cross-section against 0.035 m (+10 %) and says FAIL for a thicker one.
- Open: the connector's head model (`head`, 0.15 m) stays at the winch when the connector hangs on the cable: KAS moves nothing of it to the connector body in the native host (the traced parent changes are only the collider and the two anchors), so a released bare connector shows the cable ending in nothing. Where the real game's head follows the body is not known from the DLL's behaviour here.
