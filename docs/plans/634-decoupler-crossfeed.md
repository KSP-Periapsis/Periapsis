# 634-decoupler-crossfeed.md — Decouplers and pylons can pass fuel (crossfeed toggle)

**Status:** DONE (2026-10-24, owner-approved in the request).
**Branch:** `634-decoupler-crossfeed`
**Fixes:** owner report 2026-10-24: the stock Stratolauncher shows 0 dv in its first stage because its structural pylon should allow crossfeed and did not.

## Problem
Every decoupler edge cut the feed section, whatever the file said. `ModuleToggleCrossfeed` (decouplers, pylons, radial decouplers) was never read.

## Change
- `data/Craft/CraftPart.CrossfeedStatus` reads the module's `crossfeedStatus` from a craft.
- `sim/Craft/PartCrossfeed.cs`: the module's flags (`toggleEditor`, `toggleFlight`), the default (the part config's `fuelCrossFeed`, true when absent), `EffectiveOf` (file value, else default, null for a part with no toggle) and `DecouplerNameSet` (the session's decoupler names plus which flow by default, for saved vessels that say nothing).
- `CraftAssemblyPart.CrossFeed`; `ActiveEngines.BuildFeedSections` does not cut at a decoupler that flows. Staging, drop order and separation are unchanged.
- Editor: `PartLaunchSettings.CrossFeed` (unset = default), the "Crossfeed: On/Off" row and action, the craft loader and writer (the module is written for every part that has it), the snapshot the stage analysis reads.
- Flight: `ToggleCrossfeed` part action (`DemoFreePlaySession.Crossfeed.cs`), saved as `crossFeed` on the vessel's part node.

## Evidence
- Stock Stratolauncher (editor analysis, 9 toggle parts, 6 on): per-stage dv 6830, 0, 1009, 1526, 0, 0, 3374 (total 12,739); with every crossfeed forced off 0, 0, 1009, 1526, 0, 0, 3374 (total 5,909).
- Harness `staging` with the Stratolauncher on the runway: the flight stage stack reads the same 6,829.9 m/s for stage 6 and 6 engines burn after the first stage request.
- `tests/Periapsis.Sim.Tests/DecouplerCrossfeed634Tests.cs`: silent file takes the config default, stated value wins, feed cut or not, editor action and craft file round trip, saved-vessel default, Stratolauncher dv.
