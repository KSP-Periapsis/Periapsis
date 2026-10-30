# 758: Crew transfer and resource transfer

**Status:** approved by the owner 2026-10-29 (backlog stub `crew-resource-transfer`, now deleted). Follows the original's behaviour.

## Goal
In flight the player can move a crew member to another part with a free seat (same vessel, including across a dock), and move a resource between two parts' tanks at a flow rate. The research building's level gates the long transfers in a career game, and the original's difficulty option "Resource Transfer Obeys Crossfeed Rules" is a game setting with the original's default.

## What the original does (and what is read from the install)
- Crew: a crewed part's window offers "Transfer Crew" (`#autoLOC_6001317`); the player picks a destination part with a free seat; a full part says "This part is full" (`#autoLOC_111558`); a blocked hatch refuses ("Hatch is obstructed", `#autoLOC_111978`).
- Resources: two parts are chosen, one resource is sent Out of or In to the other at a rate (`#autoLOC_135800` "Select a part to transfer ... to", `#autoLOC_238567` "Nothing to transfer", `#autoLOC_237449` "A transfer is already in progress"). A resource whose definition says `transfer = NONE` (solid fuel, ablator) cannot be moved; `PUMP` can (`ResourcesGeneric.cfg`, 10 of 10 definitions).
- Setting: `ResourceTransferObeyCrossfeed` in the difficulty `AdvancedParams`: False in 15 of the 16 shipped mission/scenario blocks, True in 1. Default **off** `[P]` (the same count method as the other options of `DifficultyPresets`). Label `#autoLOC_140960`, tooltip `#autoLoc_6002207`: "Prevents manually transferring resources across parts that cannot crossfeed with each other."
- Research building (`FacilityLimits.ResourceTransfer`, already in `FacilityLimitsTable`: off at level 1, on at 2 and 3 `[P]`).

## Design (ours where the data is silent, marked `[H]`)
- **Crew** (`sim/Crew/CrewTransfer.cs`, pure): `Refusal` and `Move` over the vessel's seat map. Refused: not aboard, same part, destination without seats, destination full, hatch blocked (source or destination). A docked vessel is one vessel here (`World.TryDock` merges the part lists and the crew), so "across a dock" is the same call. A hatch is blocked when the point just outside the part's hatch (where `GoEva` would put the person) lies inside another part's box `[H]`; a part with no hatch is never blocked.
- **Resources** (`sim/Resources/ResourceTransfer.cs`, pure): the path between two parts in the part tree is classified (`TransferPath`): crosses a decoupler edge, crosses one whose crossfeed is off (the feed-section cut of `ActiveEngines.BuildFeedSections`), crosses a docking joint. `ResourceTransferRules.Refusal` combines the path, the setting and the career gate:
  - same stage (no decoupler, no dock between): always allowed;
  - across a decoupler: refused when the setting is on and the decoupler does not cross-feed; needs `ResourceTransfer` in a career game;
  - across a dock: needs `ResourceTransfer` in a career game (docking joints always cross-feed);
  - a tank with flow mode `NoFlow` (solid fuel, ablator, EVA propellant) cannot be moved (`transfer = NONE` `[P]`).
  `Move` takes units from the source part's tanks of the resource and puts the same units into the destination's (the same resource has one density, so mass is conserved), never below 0 or over capacity.
- **Rate** `[H]`: 20 units a second (the original does not store it in a file we read); the window's rate slider sets 5 to 100 % of it.
- **Session** (`DemoFreePlaySession.Transfer.cs`): `CrewTransferTargets/Refusal/TransferCrew`, `ResourceTransferRefusal`, `StartResourceTransfer`, `StopResourceTransfer`, `ActiveResourceTransfers`, stepped in `Step` (a transfer ends when the source is empty, the destination full, a part gone, or another vessel is controlled). The setting is `GameDifficulty.ResourceTransferObeysCrossfeed` (`DifficultyOptions` row in Systems, label from the dictionary), stored in `game.json`.
- **Head**: part-window actions "Transfer: <name>" (per crew member) and "Transfer resources" open two small windows (`CrewTransferWindow`, `ResourceTransferWindow`, kit styled, `UiKit.TitleBar`/`WindowStyle`/`FitToScreen`/`CloseOnEscape`, like the KAL window from its part action). The crew window lists destination parts with free seats; the resource window lists the other parts that hold the resource, with Out / In / Stop and a rate slider.

## Not done
Docking ports always cross-feed (no crossfeed toggle on a port is modelled); the original's gesture of selecting two tanks (alt + right-click) is not copied, the part window is the entry; a transfer runs on the controlled craft only; the blocked-hatch test reads part boxes (drag-cube extents), which can report a hatch blocked that the original's colliders would clear (Slim Shuttle: two of its three cabins).

## Checks
- `CrewTransfer758Tests`: free seat, full part, no seats, blocked hatch (a box over the hatch), same part, not aboard.
- `ResourceTransfer758Tests`: the path classes, the rules (setting x decoupler crossfeed x career gate x dock), `Move` conserving units and mass, rate stepping, stop conditions; the difficulty option's default and round trip; a real `World.TryDock` merge for the dock case.
- Harness `-harness transfer` (pictures of both windows, a transfer across a dock, a refusal).
