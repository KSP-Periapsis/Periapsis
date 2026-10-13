# 213-facility-biomes.md — Space-centre buildings count as their own biome

**Status:** DONE (2026-10-13). Pad, runway and buildings report themselves as the biome while touched.
**Branch:** `213-facility-biomes`
**From backlog:** `facility-biomes` (owner request after plan 210).

## Goal

A vessel touching a space-centre building, or resting on the launch pad or runway, reports that facility as its biome
("Landed, LaunchPad" / HUD shows the facility's display text) instead of the map biome under it (plan 210 reads `Shores`
on the pad). Leaving the building returns to the map biome.

## Known so far

- The biome maps hold no facility sub-locations (`docs/14` §7.22.5). Science result keys name some anyway (`KSC`,
  `LaunchPad`/`Launchpad`, `Runway`), so the original treats facilities as pseudo-biomes.
- `VesselCollisionProbe` (plan 042) measures the vessel's collision spheres against the `FacilityCollision` layer and
  calls `DemoFreePlaySession.ReportFacilityContacts` each step; ground surfaces of the site are told apart by
  `FacilityCollisionBuilder.IsGroundSurface`. Contacts carry no facility identity today.
- Facility names are data literals from the facility catalogue (`docs/17`), the same names the loading ticker shows
  (`LaunchPad`, `Runway`, `VehicleAssemblyBuilding`, …). Connector pieces (`*_grounds_*`) are paths, not facilities.

## Rules

- **Touching** = the probe reported a contact (structure or that facility's ground surface) with a collider under a
  facility's root this step, or the vessel is landed and its support contact is such a collider. Connector pieces and
  open terrain do not count.
- The pseudo-biome is the facility's catalogue name; its gameplay key is that name (no spaces already); display text is
  the name split at capitals ("Vehicle Assembly Building") [H] — no display key exists in the data for these.
- Precedence: facility (if touching) over map biome. Several facilities at once: the one with the most contacts, ties by
  catalogue order.
- Throttling and readouts as plan 210 (`CurrentBiome`, HUD, vessel list, harness `CurrentBiome`).

## Implementation

1. Probe: each contact carries the owning facility name (walk to the facility template root; the prewarm/host already
   names roots by `StructureName`). `ObstacleContact` or the report call gains the name.
2. Session: `CurrentBiome` applies the rule; a `FacilityBiome` field on the result says it came from a facility.
3. Harness: `CurrentBiome()` shows the source; a check that drives a vessel onto the runway or sits on the pad.

## Verification

- Unit: precedence, connector excluded, tie-break, display splitting.
- Live: `Kerbal X` on the pad reads `LaunchPad`; a plane on the runway reads `Runway`; a rover/plane moved off the
  site reads a map biome again. Regression: two `Passed!` lines.

## Outcome

- Suite: Data 777, Sim 2253 (16 new `FacilityBiomes213Tests`).
- How touching is detected: the pad is a sim-side deck the probe never sees, so resting on it (`SpawnedOnPad`, landed,
  `_standingOnPadDeck`) counts as one `LaunchPad` contact. Everything else comes from `VesselCollisionProbe`, which now
  reports the facility of each touching collider (`FacilityIdentity` on tiered roots; connectors untagged): sweep hits,
  wheel/leg rays in contact, hull points within 0.25 m, and the support cast. Reports expire after 1 s.
- Live: `Kerbal X` on the pad reads `LaunchPad`, HUD "Landed, Launch Pad". `Aeris 4A` on the runway reads `Runway`
  (probe `[Runway,Runway,Runway]`) once real frames run; `StepSim` alone does not run the probe. Leaving the site was not
  driven live; the return to the map biome is unit tested (empty report, 1 s expiry).
