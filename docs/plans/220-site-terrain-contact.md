# 220-site-terrain-contact.md — Paving is solid, grass is 1 m lower, and a rover can drive down to it

**Status:** DONE (2026-10-13). Drop back to 1 m; contact follows the drawn terrain, paving from the site probes; rovers drive off the runway down the shoulder onto the grass.
**Branch:** `220-site-terrain-contact`
**Fixes:** known-bugs "Space centre: terrain pokes through the paving after plan 217".

## Goal

The space centre's terrain is drawn 1 m below the paving again (no poke-through), and contact follows what is drawn: a
craft on the runway or an apron rests on the paving, a rover that leaves it rolls down the runway's grass shoulders
onto the grass and rests on the grass the player sees.

## Problem

- Plan 217 cut the render drop to 0.15 m; the owner sees terrain poking through the paving at random places.
- Contact used the levelled plane everywhere inside the site (1 m above the drawn grass), so before 217 craft floated
  on the grass.
- First cut of this plan (`SurfaceQuery.ContactRadius` → drawn terrain via new `DrawnGroundRadius`; drop back to
  1.0 m), measured live with the Bug-E buggy on the runway: **it sinks 1 m into the runway.** Site hits show the wheels
  0.6 m under the slab top, contact radius = drawn terrain. Two places assume "terrain is the paving":
  - `RestingSurfaceRadius` (rigid rest / pin / impact radius) knows the pad deck and roofs, not ground-tagged paving;
  - `HullSurfaceProbes` drops ground-tagged hull hits ("the terrain/deck the base probe already finds").
  Once a craft is inside the slab, its rays start inside the collider and never find the top again.

## Solution

Keep the first cut (`DrawnGroundRadius`, `ContactRadius` on the drawn terrain, `FlightGroundCollider` on it, drop
1.0 m). Then:

1. **Paving from the probes.** `RestingSurfaceRadius` also considers the current (not aged) site hits under the craft:
   every wheel site hit (`_siteSurfaceHits`) and every hull hit (`CurrentHullSurfaceHits()`, ground-tagged *and* roof).
   It takes the highest hit radius. A report saying "nothing" for every element and hull point means grass: the drawn
   terrain stands.
2. **Hull ground hits become planes.** `HullSurfaceProbes` makes a bounded plane for ground-tagged hits too, not only
   roofs, so the hull contact path stands on paving that is above the terrain.
3. **Before a report exists, the paving is assumed.** When no site report is current (none yet after a spawn,
   headless tests, reports aged out) and the craft is inside a levelled site (`ElevationSampler.SiteInfluence > 0` at
   its position), the levelled plane (`SurfaceQuery.GroundRadius`) is the resting surface, *and* the wheels' fallback
   terrain probe uses the levelled plane. Without this a runway spawn sinks before the first probe report, and every
   headless runway test changes behaviour.
4. **Wheels.** `PreferredGroundProbe` already prefers a site hit within tolerance. With paving 1 m above the drawn
   terrain the site hit is nearer, so it wins. Off the slab the per-element hit is null and the terrain fallback is the
   drawn terrain, so the wheel drops to the grass. Check `SiteSurfaceBelowTerrainToleranceMetres` still makes sense
   (it was for slabs *below* the heightfield).

Out of scope: launches at a later UT (separate known-bug).

## Verification (live, harness)

| Case | Expected |
|---|---|
| Buggy launched on the runway (`DescribeGroundGap`, `Describe`) | rests on the slab: vessel − contact ≈ 0.6 m + 1 m above drawn terrain; site hits not negative; not crashed |
| `PlaceOffset(60)` onto the grass | rests on the drawn grass (comAboveContact ≈ 0.6 m); wheels on the ground in a side render |
| `Drive` off the runway's side across the shoulder | follows the slope down, no crash, no part lost; ends on the grass |
| A wheel-less craft on the runway (stock VAB craft, runway site) | rests on the slab, does not sink |
| Pad launch | unchanged (`restingOnPad` true) |
| Renders across the space centre (overview, several facilities) | no terrain poking through the paving |
| `dotnet test Periapsis.sln` | two `Passed!` lines |

## Outcome

Steps 1–4 implemented by Sonnet (`ResolvePavingRadius`, `SiteReportCurrent`, `HighestCurrentSiteHitRadius`,
`InsideLevelledSite`, `TerrainGroundProbe(levelled:)`, hull ground hits as planes), reviewed; first cut
(`DrawnGroundRadius`, `ContactRadius`, `FlightGroundCollider`, drop 1.0) by me.

| Case | Result |
|---|---|
| Buggy on the runway | rests on the slab: 1.58 m above the drawn terrain, wheel site hits +0.35 m (first cut alone: sunk, hits −0.60 m) |
| Buggy driven 140 m across the runway and off its side (`DriveRunway`, live) | 0 impacts, 26 → 26 parts, peak pitch 16° at the edge; site surface under the wheels from +0.99 to −0.49 m relative to the drawn terrain (the shoulder); ends on the grass, 0.63 m above the drawn terrain, tilt 0.1° |
| `Kerbal 1` (no wheels) on the runway | lowest point 0.39 m below the slab top, tilt 17.1°; **same on `main` without this plan** (0.34 m, 17.1°): the known VAB-craft-on-runway tip, not a regression |
| `Kerbal 1` on the pad | resting on the deck, landed, nothing broke |
| Space-centre overview and close renders (daylight, `SetDaytime`/new-game clock) | no terrain through the paving; the dark patches visible at 0.15 m (plan 219's overview) are gone |
| `dotnet test Periapsis.sln` | Data 806, Sim 2302 (6 new) |

Note: the owner's earlier "missing grass segment between the research and assembly buildings" may be the same
poke-through (that report was made at drop 1.0, though). Left open in known-bugs for a look.
