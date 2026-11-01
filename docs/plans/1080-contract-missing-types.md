# Plan 1080: the leftovers of the missing contract types (expansion baseline, measured research)

**Owner, 2026-11-01** (backlog `contract-missing-types`, started without a separate go-ahead). Install values `[C]`, the original's behaviour followed where the install data says it, everything else `[H]`. Single slice; nothing remains.

## Decisions (none open)

- **Expansion baseline: taken at the accept.** The offer records what it asks to add (`ContractParameter.AddedSeats`, and `Asked` on a resource or crew request row: "this much more than the vessel held"). At the accept (`ContractEngine.RebaseExpansion`, called from `SnapshotExclusions`) the seats, resource amounts and crew counts become "what the named vessel holds then plus what was asked", the title texts are rewritten, and a capability the vessel gained between offer and accept is dropped from the asked list. A contract saved before (no `AddedSeats`) keeps its absolute figures. A part request the vessel gained meanwhile stays as asked (the engine cannot name another part at the accept); `[H]`.
- **Field research measures the science gained.** A research line made now (`MeasuresGain`) adds the ledger's value of each result of its subject (`ScienceEvent.ValueEstimate`: a transmission at its loss counts less) to `Gained`, and is done when `Gained` reaches the line's worth (0.8 of the subject's remaining science at the offer). Mission Control reads "Science gained: x of y". A line saved before is done by any result, as before.
- **Mobile outpost: nothing to add.** The install's text for it is "The outpost must be on motorized wheels" (`#autoLOC_7001018`); the original checks that and no more. The stub's wish for a driven or moved rover is our own and is dropped.
- **Asteroid station text: nothing to add.** The install has only the word "Asteroid" (`#autoLOC_7001015`), so the line stays ours.
- **Splashed away from home: an engine gap, not a contract one.** The data names one ocean body (`TerrainDisplayRule.OceanBodyIds`), so no other body has a splashed situation to ask for; `ReachableScienceSituations` is right as it is.

## Tests

`ContractVariantTests`: an expansion re-based at the accept (seats, resources, crew, title; the offer's old figure no longer completes it), a research line counting the gain (two transmissions at 3 of 8 do not finish it, a recovery does). The existing research completion test passes the value of each result.
