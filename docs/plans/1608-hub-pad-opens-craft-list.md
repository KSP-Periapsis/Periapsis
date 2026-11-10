# 1608: the hub's launch pad always opens the craft list

**Status:** implemented (owner pre-approved the fix, 2026-11-10).

## Problem
Owner, 2026-11-10: in the space-centre hub of a game with vessels in orbit, a click on the launch pad went straight into
the flight (the active vessel) instead of showing the saved-craft list. Cause: `HubFacilityRules.Resolve` returned
`HubClickKind.ResumeFlight` for the pad whenever the session held a vessel (a rule carried over from the Unity head,
plan 037); the hub already has a Resume flight button and the tracking station for that.

## Change
- The pad always resolves to `OpenCraftPicker`; `HubClickKind.ResumeFlight` and its hover hint are removed.
  The picker already says that the flight in progress is saved when a craft is launched.
- The Resume flight button (`HubView`) is unchanged and is the way back into the flight.

## Tests
- `HubFacilityRulesTests.Pad_OpensThePickerForVabCraftOnThePad_WhateverIsInTheWorld` (vessel and no vessel).
- `-harness hub`: after returning to the hub with a vessel kept, a pad click must open the craft list and stay in the
  hub; Cancel, then the Resume flight button must resume the flight.
