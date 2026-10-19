# Plan 374 - debug teleports must not lose crew

**Status:** implemented. **Touches:** `sim/Presentation/DemoFreePlaySession.Debug.cs`, `tests/Periapsis.Sim.Tests/DebugTeleportLoss374Tests.cs`. Related: 332 (debug window), 344 (crew loss by mode), 364 (messages), 338 (camera after teleport).

## Problem
Owner: "Set orbit" put the craft in orbit, but a "Crew lost" message was posted.

## Investigation
Every debug action was run with a crewed craft (a one-seat pod; Kerbal X and Kerbal 1 from the pad; Kerbal X flying under thrust) and the roster, crew aboard, vessel count and message log compared before and after.
- Pad to orbit at 100 km, orbit to a moon surface, moon surface to orbit, land then orbit again: roster unchanged, crew aboard, vessel count unchanged, no loss or crash message. No stale vessel record, no ghost copy (a released launch clamp is a ground fixture that the existing distance rule removes), no ground-impact or velocity-change crash from the old position.
- Orbit placed **inside the atmosphere** (2, 20 km on the home body): the craft is at orbital speed in thick air, a part overheats within seconds, the pod is removed and its crew lost: "Crew lost: ... (Kerbal X)". Not a stale record: a real loss, and the roster showed them Available (sandbox returns lost crew at once), so nobody was permanently gone. 45, 69 and 80 km survived the first ten seconds; the thermal model still destroys parts at any altitude where the air is thick enough over time.
- Cause: the placement allowed any altitude, including below the atmosphere top, where "orbit" is not a state a craft survives. The loss message was truthful.

## Fix
- `DebugSetCircularOrbit` refuses an altitude below the body's atmosphere top, with the reason and the top altitude; nothing moves.
- Both placements (orbit, land; go-to-site uses land) post one neutral "Debug: moved" log line, so the log explains the jump.
- No crash, impact or loss detection is bypassed: the cases that were checked did not need it.

## Tests
`DebugTeleportLoss374Tests` (9): each placement with crew aboard keeps roster, crew and vessel count, posts no crew/lost/crashed message, posts exactly one "Debug: moved"; low orbits are refused and change nothing; a craft flying under thrust moved to orbit loses nobody.

## Follow-up: Allow dangerous
The debug window has an "Allow dangerous" checkbox (unchecked by default) beside Set orbit. `DebugSetCircularOrbit(..., allowUnsafe)` skips the atmosphere-top check when set, so the owner can place an orbit inside the atmosphere on purpose (the craft may burn up). The refusal message names the checkbox. Test: `Allow_unsafe_places_an_orbit_inside_the_atmosphere_and_refusal_mentions_the_checkbox`.
