# 785 - Editor crew panel: empty seat first

**Fixes:** known-bugs entry "Editor crew panel: no "empty" choice for a seat" (removed).

## Problem

A seat's pick list in the editor crew panel (`EditorCrewAssignment.Options`) listed Empty last, after the default fill and all
crew, so it was easy to miss. In the original the seat's list starts with the empty choice.

## Change

`Options` now returns: Empty, default fill, professions, tourists. Choosing Empty already stores `(empty)` in the seat and
`Manifest()` leaves it out, so the craft launches with the seat unfilled (it is not saved in the craft file, as before).

## Tests

- `Contracts640Tests`: order of the list (Empty first), and a new test that choosing Empty empties the seat and the manifest
  leaves it unfilled.
- Harness check in `EditorCheck.Staging.cs` (crew window) asserts the same order on the real pick list.

## Outcome

Quick tier and the targeted tests pass.
