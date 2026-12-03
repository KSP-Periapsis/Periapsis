# KIS on an EVA person: what plan 2119 left

Plan 2119 ([`../2119-kis-eva-kerbal.md`](../2119-kis-eva-kerbal.md)) gave a person outside KIS's inventory, grab, carry, put down, attach to a craft, detach, equip and the
stock interplay. These are the pieces it did not build, each a feature (open defects are in `../known-bugs.md`). Everything runs from KIS's own DLL in the native host; none
of it is hand-written mod support.

- **Attach with a tool.** The wrench's and screwdriver's `ModuleKISItemAttachTool` pointer mode (attach or detach a part of a craft with the equipped tool, with KIS's own
  skill check and the electric screwdriver's charge). The check of plan 2119 used the bomb, an item that mounts with no tool. Needs the equipped tool of slice 7 and a harness
  that holds the tool's key; not run.
- **The pointer's own keys in a flight.** R (next node), B and N (offset), Shift (fine steps) and the rotation keys reach KIS (the keyboard forwarder, slice 2) but were never
  pressed while the pointer was up: what they change in KIS's pointer, and the drawn preview's turn, are unread. A stack mount on a node (no KIS item of the install has one:
  a stock part carried by hand) is unit-tested on the sim side only.
- **An item equipped as a part, and a helmet item.** `equipMode = part` (the backpack container, `SEP_Box`) makes a part on the person: the coupling guard (`OnPartCoupled`
  ignores a person as the target) is untested in a flight, and the item is drawn like the others. KIS's helmet slot hides the stand-in's helmet transform; the head's own figure
  keeps its helmet on.
- **A part with parts on it as one grab or attach.** KIS lets a person grab a part that holds others (the assembly under it goes with it); the sim refuses a move or an
  attach of an assembly of several (`ExternalAttach`, plan 2119 slice 5). The same for a part that lay free and is moved onto a craft through `Part.Couple` (`MoveAttach`): tested
  in the sim, not run through the provider.
- **A pod's inventory and a crew transfer.** `onCrewTransferred` on boarding and KIS's pod inventories (`invType` Pod: `KISPodInventoryLoader.AddPodInventories` on every part with
  seats) are not built: a person's items ride on their roster entry and come out with the same person, not with whoever goes out of that pod.
- **A carried KAS connector into a grappling hook or harpoon, and the person's hose connector** (`KASLinkTargetKerbal`, plan 2125): the grab, the carry, the plug into a JS-1 socket, the drop
  and the return run; the same "Attach connector" button on a hook or harpoon target and the second person module (link type `MdHose`, resource connectors) were not run.
- **Hands on the real keyboard and mouse.** Every KIS check scripts the forwarder (a background harness window has no keys): a real keyboard and mouse, including the world-button
  rule over the windows (a press over a KIS window is the window's), and the key-bindings page's rows in the settings window (the rows are read from the real page in the check
  of slice 8, not photographed) were not tried by a person.
- **The person comes out 8.5 to 9.4 m from the pad craft's container** in the harness (`PlaceEvaNearPart` did not move them: its sphere for that container is 8 m wide), so the
  attach check sets KIS's reach to 15 m; a player walks up. A measured start position would let the check keep KIS's own 3 m.
