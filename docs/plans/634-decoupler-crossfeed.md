# 634-decoupler-crossfeed.md — Decouplers and pylons can pass fuel (crossfeed toggle)

**Status:** DONE (2026-10-24, owner-approved in the request).
**Branch:** `634-decoupler-crossfeed`
**Fixes:** owner report 2026-10-24: the stock Stratolauncher shows 0 dv in its first stage because its structural pylon should allow crossfeed and did not.

## Problem
Every decoupler edge cut the feed section, whatever the file said. `ModuleToggleCrossfeed` (decouplers, pylons, radial decouplers) was never read.

## Change
- `data/Craft/CraftPart.CrossfeedStatus` reads the module's `crossfeedStatus` from a craft.
- `sim/Craft/PartCrossfeed.cs`: the module's flags (`toggleEditor`, `toggleFlight`), the default (the module's own `crossfeedStatus`, false on every stock part: corrected from an earlier `fuelCrossFeed` reading, which turned every stock decoupler on), `EffectiveOf` (file value, else default, null for a part with no toggle) and `DecouplerNameSet` (the session's decoupler names plus which flow by default, for saved vessels that say nothing).
- `CraftAssemblyPart.CrossFeed`; `ActiveEngines.BuildFeedSections` does not cut at a decoupler that flows. Staging, drop order and separation are unchanged.
- Editor: `PartLaunchSettings.CrossFeed` (unset = default), the "Crossfeed: On/Off" row and action, the craft loader and writer (the module is written for every part that has it), the snapshot the stage analysis reads.
- Flight: `ToggleCrossfeed` part action (`DemoFreePlaySession.Crossfeed.cs`), saved as `crossFeed` on the vessel's part node.

## Evidence
- Stock Stratolauncher (editor analysis, 9 toggle parts, 6 on): per-stage dv 6830, 0, 1009, 1526, 0, 0, 3374 (total 12,739); with every crossfeed forced off 0, 0, 1009, 1526, 0, 0, 3374 (total 5,909).
- Harness `staging` with the Stratolauncher on the runway: the flight stage stack reads the same 6,829.9 m/s for stage 6 and 6 engines burn after the first stage request.
- References after the default correction: Kerbal X `launch` 3896.5029 m, 265.0219 m/s (unchanged). CPU Test 600 `launch` (`PERIAPSIS_LAUNCH_STAGE_EVERY=2`) 2587.3261 m, 114.7266 m/s, 35 parts: identical on a build of the commit before this plan, so the 0.0009 m against plan 391's 2587.3252 is drift from earlier commits, not from this plan (the craft has no `crossfeedStatus = True`).
- A toggle in flight must refresh the flight stage analysis (its cache key ignores flow): `ToggleCrossfeed` resets it; the flight toggle test caught it.
- `tests/Periapsis.Sim.Tests/DecouplerCrossfeed634Tests.cs`: silent file takes the config default, stated value wins, feed cut or not, editor action and craft file round trip, saved-vessel default, Stratolauncher dv.
