# 511 - EVA store data, duplicates discarded

**Status:** done. **Owner request:** 2026-10-22.

## Problem

A person on EVA carrying science data can store it in a part's container ("Store Experiments", plan 405), but plan 418 made the store refuse a
subject the vessel already holds, and made boarding refuse while the person carried one. The owner wants both to succeed.

## Decision (owner)

- Boarding always succeeds. Carried results whose subject the craft already holds (or that repeat inside what is carried) are discarded.
- "Store experiments" applies the same rule: a duplicate is discarded, the rest moves as far as the container takes it.
- A message says how many were discarded ("N duplicate results were discarded").

## Findings

The store action already existed (`StoreCarriedData`, listed for a person outside by `AddScienceActions` on any part with a container, pods included, in reach).
Only the duplicate rule changed; the Godot part menu lists the sim's actions generically, so there is no head change.

## Change

- `DemoFreePlaySession.Eva.cs`: `FindBoardTarget` no longer refuses on a carried duplicate.
- `DemoFreePlaySession.ScienceTransmit.cs`: `MoveBoardingData` drops duplicates before moving, posts the message.
- `DemoFreePlaySession.ScienceRun.cs`: `StoreCarriedData` discards duplicates; `BoardingDuplicate` replaced by `PostDuplicatesDiscarded`.
- Tests: `Science418Tests` EVA test now asserts store and boarding succeed with the duplicate discarded.

## Outcome

`Science418Tests`, `Science405Tests`, `InventoryEditorFlight447Tests`: 42 of 42 pass. The EVA harness was not run (the sim test covers the flow by numbers:
pod holds 1 result before and after, the person carries 0 after the store and after boarding).
