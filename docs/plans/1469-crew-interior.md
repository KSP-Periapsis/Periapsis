# 1469-crew-interior.md - the slim suit on the walking figure and the crew tiles

**Status:** DONE (2026-11-04). Godot head. **Branch:** `1469-crew-interior`. Continues the stub `crew-iva-portraits` after plan 1454. Owner: go, no approval stop; defaults follow the original game.

## Choice of slice

The stub's open items were: other rooms (needs a cost decision, 66 to 117 ms a room), switches and screens (props with no module, images from install shaders), the slim suit on EVA and on the crew tiles, the `[P]` room-to-part turn (needs readings from the original), and the unbound clips (bundle analysis). The slim suit is the one with a visible result and no open decision: plan 1454 read the save's `suit` and used it for the room's figure only, so a person with `suit = Slim` sat slim in the cockpit and showed as the default suit in the Crew window and outside.

## What changed

- `CrewFigureReader.PrefabNameFor(female, slim)`: `kerbalEVA_SlimSuitMale` / `kerbalEVA_SlimSuitFemale` (docs/30 section 1.1, 86 clips each, read by the same reader).
- `CrewFigureLibrary`: `Model`, `Prefetch`, `Ready` and the prefetch key carry the suit (a slim request reads one variant only: the rig or the walking figure); `Create(..., slim)` builds the slim walking figure on the frame that finds it ready (no pool and no warm-up for it: a minority of the roster; until it is read the stand-in person is drawn, as `SwapCrewFigure` already did for the default figure); `IsSlim(member)` is the one reading of the roster's suit (`PERIAPSIS_CREW_SLIM=1` makes everyone slim, diagnostic).
- `CrewPortraitTile` takes `slim` (portrait is the slim in-cockpit rig); the Crew panel and the Astronaut Complex portraits pass the roster's suit (snapshot cache key includes it).
- `VesselNodes.CrewSlim` / `OtherVesselNodes.CrewSlim` / `Boot.CrewSlimOf` choose the walking figure of a person outside; the layout key includes the suit so a change rebuilds the figure.

## Decisions

- No UI to choose a suit (the original has none in this part of the game that data shows; the save's `suit` is the source).
- Slim walking figure is not pre-built: a first slim EVA builds it in about 35 ms on the frame it is ready (measured: 34 ms), which is under the 80 ms of the default figure that justified the pool.

## Not done (stays in the stub)

Other rooms (cost decision), switches and screens, the `[P]` room-to-part turn, the unbound clips and type-95 animator values.

## Verification

`CrewFigure348Tests.The_slim_suit_walking_figures_are_named_and_read` (names, 86 clips, 0 unreadable slots, skinned meshes, both sexes). Harness `-harness eva -site pad -eva-script portraits` with `PERIAPSIS_CREW_SLIM=1`: 3 tiles built from `slimSuitIVAMale/Female` (picture read by eye: slim suit on every tile); `-eva-script ground`: `kerbalEVA_SlimSuitMale` 247 nodes, 86 clips, built in 34 ms, drawn outside (`figureNodesDrawn=247`; the script's `landed` step needs a low-seat craft and fails the same way without the change). Pictures show install content and are not committed.
