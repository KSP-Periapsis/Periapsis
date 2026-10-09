# 108-belly-landing.md — Loaded gear can be retracted: the craft settles on its hull

**Status:** DONE (2026-10-10). Plan 072c's "carrying load" refusal only applies to a craft with no hull points.
**Branch:** `108-belly-landing`
**Fixes:** the last open item of backlog `hull-ground-contact.md` (belly landing by choice).

## Goal

Retracting the landing gear of a plane standing on the runway lowers it onto its belly, as the player asked, instead of
refusing.

## Problem

Plan 072c made `PartActions.GearCarriesLoad` refuse to retract loaded gear ("carrying load", "gear is carrying load"),
because the craft was then handed to the legacy surface hold, which stood a plane 7.8 m up on its tail. Since plans 105
and 106 every craft with part extents has hull points on the ground-contact path, so the reason no longer holds.

## Solution

`GearCarriesLoad` returns false when the primary has hull points (`HullPointCount > 0`); a craft without hull data
(no part extents) still refuses. One file; the action labels and the stage-all-gear path are unchanged.

## Outcome

- Live, stock `Aeris 4A` on the runway, standing on 3/3 gear (CoM 1.602 m above the contact): `DeployAll(false, "Gear")`
  accepted for all three `SmallGearBay` ("ok", before: "gear is carrying load"). After 15 s: CoM 0.597 m, 3 hull points in
  contact, roll 5.7°, ground speed 0, landed, not crashed; HUD "impact 0.3 m/s: nothing broke". Capture
  `unity/Temp/captures/capture-108-belly.png`.
- `dotnet test`: existing `PartActionSessionTests` (18) pass; no test pinned the refusal, and none was added (the test
  fixtures have no part extents, so they keep the refusal path).
