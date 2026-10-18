# Career 03: facility upgrades and their limits

**Size:** L. **Depends on:** 01, 02. **Ships:** per-building levels (not one global tier), upgrade purchases, and the limits each level imposes.

## Goal

In career each building has its own level (1-3) and is upgraded for funds from the hub. Levels gate: part count and mass and size in the editor, manoeuvre nodes and patched conics, EVA and flag planting, crew count, contract slots and strategies, tracking station features and the DSN power (commnet 08). Sandbox and science treat every building as the top level (science: the R&D level may limit the tech tree, step 07).

## What exists to build on

- `GameInfo.FacilityTier` (one global tier), `FacilityTiers` plumbing through the hub, editors, runway (plans 252, 310), `docs/17` facility prefabs per tier per building (three prefabs per facility node), `HubFacilityRules`.
- Editor and flight code already has the individual limits as constants or none: part count, mass, vessel size, node count.

## Data to decode

- **Upgrade costs per building and level** and **the limits per level** are not known to be in a cfg. Look first in the facility `Facility` component records of `sharedassets` (docs/17 section on the facility `scriptId`s) and in the localisation dictionary (the upgrade tooltips read "max parts: ..", "max mass: .." and so on). Expected limits to find, per building:
  - Vessel Assembly (and Spaceplane Hangar): max part count, max mass, max size (x y z) by level; the original's numbers are, from play memory, (30 / 18 t / 15x10x15) at level 1, (255 / 140 t / 30x20x30) at 2, unlimited at 3 **[OBS: verify, do not trust this memory]**.
  - Launch Pad / Runway: max mass and craft size by level **[OBS]**.
  - Tracking Station: patched conics, number of tracked objects, map-view features, DSN power (commnet).
  - Astronaut Complex: crew cap per level, EVA, flag planting availability.
  - Mission Control: concurrent active contracts, strategy availability.
  - Administration: strategy slots and max commitment (step 12).
  - R&D: tech tree access and science points per experiment cap (step 07).
  - Flight Control / manoeuvre nodes: number of nodes (Tracking Station level 2+ in the original) and patched conic draw count.
  - Upgrade funds cost per building per level.
- Whether the building meshes change per level is already known (the three prefabs, docs/17), so presentation needs nothing new beyond picking per-building tier.

## New shared sim rules

- `FacilityLevels` data catalogue (above) and `FacilityLimits` rule class: `For(building, level)` returning a record; `Current(career, building)`.
- Replace `FacilityTier` use with `FacilityLevels` per building. `GameInfo.FacilityTier` stays as the sandbox/science-mode fixed value and as the fallback; migrate: a game with a stored tier and no career data uses it for all buildings.
- Editor validation (`EditorLimits`): hard stops placing parts past part count, and a launch-time check of mass and size; the message says which limit and which building level to upgrade.
- Flight: node limit and patched-conic count from the tracking station; EVA allowed from the astronaut complex level; flags likewise.
- `TrySpend` for an upgrade; an upgrade is immediate.
- Facility **damage** (the original lets a vessel crash into a building and the building is destroyed, repairable for funds) is a stretch not built here; leave a note.

## UI

Hub: clicking a building (already focusable) shows an info panel with the level, its benefits and an Upgrade button with the cost (career only). A disabled upgrade explains the missing funds. Editor: part count and mass readouts show the limit (red when exceeded). Flight map: the missing-feature states (no node placement) show a short message naming the building.

## Save format

`career.json`: `facilityLevels` map building id to level. Missing = level 1 in career (the original start), 3 elsewhere. Revert: facility levels do not revert.

## Verification

Unit: limits table lookups, validation of a craft just inside and just outside each limit, upgrade with exact funds and one short, migration from `FacilityTier`. Harness: new career game, assert the VAB refuses the 31st part at level 1, upgrade, accept it; node placement blocked then allowed after a Tracking Station upgrade; the pad and runway at tier 1 (known stand-off bug) are covered or recorded as still open.

## Risks

The limits are not in data we have found; if they are not decodable, the original's values must come from the owner's observation (they are on the in-game upgrade tooltips, easy to copy). The tier-1/2 runway stand-off in `known-bugs.md` surfaces here as real gameplay: plan the fix inside this step. The editor must not lock a user out of an already-built craft from a loaded save.

## Owner observations needed

Every limit and upgrade cost per building and level (screenshots of the upgrade tooltips are enough); starting levels in career.
