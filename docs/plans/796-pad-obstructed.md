# 796 - Launch site not clear (a launch onto an occupied pad is refused)

**Fixes:** the known-bugs entry "Launching onto an occupied pad removes the craft standing there" (deleted).

## Problem

Plan 794 kept every vessel through a launch except one within 100 m of the launch point, which was dropped silently. The original refuses the launch.

## Outcome

- `TrySpawnCraftAtSite` refuses when a craft or person rests within 100 m of the site's launch point (the controlled one by the session's state, the rest by their held
  point; a flag does not obstruct): `SiteSpawnResult.Obstructed` lists them, nothing is changed. `LaunchObstructionsAtSite` reads the same, `ClearLaunchSite` recovers
  each (a vessel that cannot be recovered, debris, is terminated) so the launch can go on.
- The hub launch (`LaunchFromHub`) shows a `ConfirmDialog` with the install's texts: title `#autoLOC_253369` ("<site> not clear"), a line per vessel `#autoLOC_253374`,
  the confirming button `#autoLOC_253379` ("Clear the <site> and proceed (Recover <vessel>)"), cancel `#autoLOC_253384` ("Abort the launch"). Confirm clears the site and
  launches again; cancel changes nothing. `ConfirmDialog` takes an optional cancel label.
- `TrySpawnCraftOnSurface` no longer drops any other vessel; it still replaces the controlled craft resting on the point (a revert's craft) and the clamps a previous launch
  released there (they are fixtures, not craft).
- Tests: `LaunchSiteObstructionTests` (refusal changes nothing, clear then launch, station in orbit not in the way, the texts); `SiteSpawn260Tests` updated.

**Not done.** A revert of a flight with no launch record (a run started from the command line) launches again with the flown craft still on the pad, so it asks too.
