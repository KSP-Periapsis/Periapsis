# 2133: a carried KAS connector and its hose or cable are drawn on the right craft

**Status:** owner approved the work (2026-12-01). Branch `kas-hose-carry-drawn` (from `experimental-native-modssupport`, tip eb85ad82). Not verified in the owner's own game: see Open.

## Problem

Owner playtest (full modded install): on EVA, after "Grab connector" on a KAS part (first reported on the RTS-1 hose, then the winch's cable), KAS's "To drop the connector..." message shows but nothing is drawn: no connector on the person, no hose or cable. Plan 2125 had made the winch's cable drawn while carried and its harness passed.

## What was checked (all read back from the provider and from the head's scene tree)

- **The provider reads the objects**, for the winch (MdCable) and the RTS-1 (MdHose), also through grab, drop with Y, pick up with Y, drop, pick up again, with the GUI pass running: the pipe mesh (70 vertices, 2.3 m at 1 m from the winch, 10.8 m at 10.6 m for the hose) under the source part, the connector head (306 vertices, `KAS_portm_cs`) and the 117-vertex sphere under the person's part while carried, the head back under the winch when dropped. No exception. Layer 21 is not the pipe's layer; the objects are not skipped.
- **The head draws them** in the harness (`-harness kas-cable`, `PERIAPSIS_KAS_EVA=1`): KAS only, a 16-mod set, with a boarding and a second EVA first (`PERIAPSIS_KAS_EVA_REBOARD=1`), and the RTS-1 with its hose (`PERIAPSIS_KAS_EVA_PART=KAS_RTS1`, a GP-20 Pylon as the socket): the pipe node in the tree and visible with the mod mesh's length, the connector head node 0.15 to 0.23 m, and after the plug the hose still drawn toward the pylon.
- Where the connector is by the mod's own patch (`Patches/MM-Kerbals.cfg`): `equipBoneName = **/bn_jetpack01`, so on the person's backpack, not in the hand. It is 0.15 m long on a 3.5 cm cable (winch) or a 7 cm hose: small from a camera behind the person.
- The owner's log: one `NullReferenceException` in `KASLinkTargetKerbal.OnGUI` once, and a `MissingMethodException` for `FlightGlobals.FindPartByID(UInt32)` in `AbstractLinkPeer.RestoreOtherPeer` (a saved link restored at flight start); neither reproduced here.

## Cause found (a defect, whether or not it is the owner's)

A part id is unique in a vessel, not in the world (`CraftAssemblyPart.PartInstanceId`, `name_N` from the craft file): a craft launched twice has the same ids twice, and the owner's world held 35 vessels. The head's `ModRenderNodes` chose the holder of a mod object by part id only, the first vessel that has it (the controlled one, else the first of the other drawn vessels in index order). With an older copy of the craft lying on the pad, the carried cable or the connector head was put under the older copy's winch, in its frame, far from the person. The provider's records already carry the right `VesselKey` (the test below).

## Change

- `ModRenderNodes.Update(..., Func<int, string>? vesselKey)`: the holder is found by (vessel key, part id): the controlled vessel only for its own key, another vessel only for the vessel whose key it is. The change signature now also holds the controlled vessel's part list, key and node count (a person who boarded and went out again is a new vessel behind an unchanged objects list). `Boot` passes `DemoFreePlaySession.ExternalVesselKey` (made public: it was private, same body).
- Harness `KasCableCheck.Eva.cs`: the connector head must be in the tree, visible and 0.05 m or more; the pipe must still be drawn after the plug; `PERIAPSIS_KAS_EVA_REBOARD=1` (out, board, out again before the grab); `PERIAPSIS_KAS_EVA_PART=KAS_RTS1` (hose and pylon). `KasCableCheck.cs` adds the pylon craft for that case.

## Tests

`modhost/Tests/KasFromDllTests.ConnectorHose.cs` (`PERIAPSIS_MOD_CORPUS`): the winch through grab, drop, key pick-up, drop, pick-up (cable under the winch's own vessel, the head under the person while carried and under the winch when dropped); the RTS-1's carried hose reaches the person; a craft launched twice has its cable read under its own vessel key. They pass on eb85ad82 too: the provider was right, the holder choice is the head's and has no unit seam (it is Godot node code); the harness is its check. The duplicate-craft case could not be run in the head: with a second copy of the craft added, "Grab connector" was refused as "too far away" in the harness (the same steps in the modhost test were accepted), not looked into.

## Open

- The owner's exact failure was not reproduced; the part-id clash is a defect found by reading, with the provider evidence, not shown in a picture. Whether it is what the owner saw is unconfirmed.
- The hose's rope keeps 30 m after a plug into the pylon (the winch's shortens to the gap): not a drawing matter, not changed.
- The connector sits on the backpack by KAS's own patch; the pictures show a thin line from the person's back (winch) or a yellow hose (RTS-1).
- `FlightGlobals.FindPartByID(uint)` is missing from the stand-in (`RestoreOtherPeer`); a link saved with a flight cannot be restored. Not changed.
