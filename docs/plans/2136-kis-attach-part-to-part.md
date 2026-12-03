# 2136: a part KIS attaches onto another part joins that craft (and detaches again)

**Status:** done on branch `kis-attach-part-to-part` (from `experimental-native-modssupport`, tip 68891ee9). Not merged.

## Problem

Owner report: on EVA with the tool equipped, a KAS JS-1 socket grabbed with KIS (G) and attached with H onto a KIS concrete base lying on the ground "fell through" the base but "seems to be attached"; hovering it with H showed "detach", but a click did nothing.

## Cause (read from the owner's quicksave and reproduced through the head)

The save held the base (`kis_concreteBase1`, type Probe) and the socket (`KAS_JS1`, type Debris) as two separate one-part vessels, so the sim never joined them. KIS did attach in the mod's own scene (the socket was coupled to the base's stand-in vessel, `lastAttach = KAS.JS1 on kis_concreteBase1 ... (surface)`), and the host then reported the attach to the flight. The flight refused it: "only a single free part is joined to a craft by a mod". The mod names a part as the running game does (`KAS.JS1`, a `.` where the config has `_`), the craft and the catalogue name it `KAS_JS1`, and `AttachExternalPart` compared the two names byte for byte. The mod's scene said "attached", the sim said "two vessels", and the socket was drawn at the sim's pose (on the ground beside the base). Detach (H and a click) is KIS's decouple of a part the sim does not have on that craft: nothing to split.

## Fix

`sim/Presentation/DemoFreePlaySession.ExternalAttach.cs`: the part name of an `ExternalPartAttached` is read as the config's name (`.` to `_`) for the catalogue lookup, the free-part check and `JoinPart`. Nothing else changed: the pose is the one KIS chose (offset and turn from the target part), the part joins the base's vessel list, the free vessel goes. Detach then works through the existing 2118 path (`SplitAtParts`).

Harness: `-harness kis-attach` (`godot/Scripts/Harness/Flight/KisAttachCheck*.cs`) on a temporary copy of the owner's save, `NativeModuleProvider.KisFlightPartHold` (a read-only diagnostic).

## Measured through the head (sun 70 degrees, temporary saves)

- Before: after G and click (grab), H held over the base and click: the stand-in vessel had 2 parts, the sim two vessels; log line `a mod's change ExternalPartAttached was not carried out: only a single free part is joined to a craft by a mod`.
- After: the sim has one vessel of 2 parts (socket's parent is the base), the socket is drawn on the base at the pose of KIS's preview and stays over 3 s, over a quicksave (F5) and a load of that save point, and the winch connector (Grab connector in the winch's window, Attach connector in the socket's window) plugs into it: link Launch Vehicle to the 2-part base vessel, cable drawn from the winch to the socket.
- Detach: H held over the attached socket and click splits the socket into its own vessel (also after the reload).

## Static attach (observed, not changed)

KIS's static attach (pointer on the ground with H held, `target Static`) sets the module's `staticAttached` to True (persisted in the save) and puts the base at the pointer. The stand-in has no joint and a non-kinematic body then; the base stays where it is put (the sim's landed vessel, unmoved over 4 s). In the owner's quicksave `staticAttached` was False: the base was never attached to the ground.

## Not fixed / observed

- A detach splits the sim vessel and the sim re-seats both pieces: the base turned from a flat pose to standing on an edge, the socket moved 0.75 m. The detach itself works; the settle after it is the sim's landed-piece rest (not this plan).
- A loaded save marks the tool as equipped but KIS reports "Tool needed" until the slot key is pressed twice (another agent's area, equip).
- The mouse of a harness run is the scripted frame of `ExternalInputForwarder.Script` (a background window's OS pointer cannot be moved); keys F5 and the tool slot key are real key events.

## Tests

`WorldChangeTests.A_free_part_a_mod_names_with_a_dot_where_its_config_has_an_underscore_still_joins_the_craft` (negative control in it: an unknown name is refused; the test fails with the normalisation removed).
