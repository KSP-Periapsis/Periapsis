# 334 task

Branch `334-tracking-station` (Godot head; Unity is frozen). Read `AGENTS.md`, `docs/plans/how-to-implement-a-plan.md`, plans 266 (UI kit), 269/270/331 (map), 273/327 (hub and clock), 122/123/286 (vessel list, switching, vessels), then `docs/plans/334-tracking-station.md`. Get the plan's open questions answered by the owner before step 4; do not guess them.

1. Shared rules first: public `IsDebris`, `TrackingStationModel`, `TrackingStationRules`, `DemoFreePlaySession.RemoveVessel` (the debris path calls it), `HubFacilityRules` always opens the station. Hand-value tests; targeted runs while working.
2. `MapView` station mode (no primary needed, no manoeuvre editor, all vessels' lines, ground markers for landed ones, `Selected` event). The `map` and `manoeuvre` scenarios must be unchanged.
3. Station HUD from `UiKit`/`UiTheme` only (list with filters, info, bodies, top bar, `TimeWarpBar`, confirm), `RunTrackingFrame` with the hub's clock, entry from the hub, Back to the hub.
4. Fly, Terminate and Recover with confirms and autosave. Hold the selection by a stable key, not an index.
5. Harness scenario `tracking` with the checks listed in the plan's Verification; pictures at 1600x900 and 1280x720; temp saves, content settings and game settings for every run; run before declaring done, fix, rerun.
6. Docs: `godot/README.md`, parity audit row 9, the plan's Outcome. Full `dotnet test` once at the end (both `Passed!` lines; `PERIAPSIS_KSP_INSTALL` set in a worktree), regression scenarios `hub`, `map`, `manoeuvre`, `vessels`, `camera`, `docking`. Do not commit to main; leave the work uncommitted for review.
