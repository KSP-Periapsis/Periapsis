# 022d-hub-round-trips.md — Round Trips

**Status: implemented.** Editor Return (autosave), flight Return, real craft on the KSC pad marker.
**Created:** 2026-08-30
**Part of:** `docs/plans/022-scene-flow-and-interaction.md` (read it first — architecture and shared decisions live there)
**Depends on:** `022a`, `022b`, `022c`

## Goal

Close the loop. From the editor you can return to the space center with your craft saved and
selected; from flight you can return to the space center and launch again. After this part the game
is playable end to end, even though it does not yet *start* at the space center — that is `022e`.

## Problem

`022c` leaves both journeys one-way. Entering the editor is a dead end: its only exit is Launch. And
flight has no exit at all — `DemoFreePlayHost` runs until the process does.

## Solution

**Editor → hub.** `EditorLaunchUI` gains *Return to Space Center* beside its existing Launch button.
Return saves the draft through the same save path Launch already uses — one save path, not two —
records the saved path in `WorldState.SelectedCraftPath`, requests a SpaceCenter intent, and loads
the world scene. Launch keeps its current behaviour and additionally records the path, so a craft
reached by either route is the one the pad marker will launch next time.

An empty draft must return cleanly rather than writing a junk `.craft`.

**Flight → hub, without a scene load.** The flight UI gains the same button. It calls the teardown
entry point `022a` added to `DemoFreePlayHost` and re-enters Space Center mode **in the same scene**:
same session, same body, same terrain. Reloading the scene would discard a live session and re-run
the whole catalogue and height-map load for no reason, and would make returning cost more than
launching.

This is the part where state accumulation shows up if it exists. Teardown goes through the same path
the session already uses to remove a vessel, and the acceptance test is running the loop twice in one
session rather than once.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorLaunchUI.cs` | Modify | Add *Return to Space Center*; both buttons record the craft path |
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs` | Modify | Add *Return to Space Center* to the in-flight UI (confirm this is where that UI is built before adding a new script) |

## Implementation Order

1. Editor return button, reusing the existing save path.
2. Both editor buttons record `WorldState.SelectedCraftPath`.
3. Flight return button, calling the `022a` teardown entry point.
4. Run the loop twice and hunt for accumulation.

## Verification

**Functional**

| Step | Expected |
|------|----------|
| Build a craft, click *Return to Space Center* | Draft saved; hub appears; that craft is the selection |
| Then click the pad | The craft just built launches |
| Return from the editor with an empty draft | Hub appears; no junk `.craft` written |
| Fly, click *Return to Space Center* | Vessel gone; hub camera; same scene; no reload hitch |
| Launch → return → launch again in one session | Second launch behaves exactly like the first |
| Editor → *Launch* directly | Unchanged from today |

**Regression:** correct mass, staging and attitude dynamics on every launch (021a–e); Surface mode,
time warp, staging and the debug overlay unaffected.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Returning without a scene reload leaves session or vessel state behind | High | Reuse the session's own vessel-removal path; the two-loop test is a required acceptance criterion, not a nicety |
| Camera state after a second hub entry differs from the first | Medium | `022b` already requires repeated enter/exit to restore cleanly; re-verify here with a vessel having existed in between |
| Two save paths drift apart in the editor | Medium | Return calls the same save path as Launch — do not add a second |
| The in-flight UI may not live in `SettingsUI` | Low | Confirm before editing; do not create a new UI script if an existing one owns that surface |
