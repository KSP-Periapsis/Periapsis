# 106-hull-for-every-craft.md — Every craft rests on its hull

**Status:** DONE (2026-10-10). Every craft with part extents is on the ground-contact path with a hull; the legacy hold
remains only where that path declines.
**Branch:** `106-hull-for-every-craft`
**Fixes:** the remaining half of backlog `hull-ground-contact.md` (craft with no wheel or leg part).

## Goal

A craft without gear or legs (a capsule, a rocket without landing legs) that comes down on its side, or tips over on
the pad after its clamps release, lies on its hull like a craft with gear does since plan 105. It does not stay pinned
upright, hover, or sink.

## Problem

Plan 105 put craft with any wheel or leg part on the ground-contact path with hull points. Craft with neither still use
the legacy surface hold (plan 065), which pins the CoM at `surface + clearance` along the radial and carries the
attitude unchanged: a capsule that lands tilted stays tilted on one point forever, and a rocket that loses balance
cannot fall over. `RebuildContactElements` returns early ("no wheel parts") so no hull is built for them.

## Solution

- Build the contact elements and hull for every craft with part extents: zero elements and the hull when it has no
  wheel or leg part. The path selection (`HasContactPath`) then covers every craft with a hull.
- Keep the legacy hold where the contact path declines (no hull data, a facility roof, out of probe range, no pre-step
  state) exactly as today.
- Check the consumers of `IsGroundContactVessel` (facility sphere shrinking, drive/rover logic, UI) still behave for a
  hull-only craft: no element means not drivable, no rover view.
- EVA characters and debris pieces are unchanged (their own paths).

## Verification

- Session test: a capsule-like craft (pod + heat shield, no legs) landed tilted 20° on a flat spinning body rights
  itself onto its base or falls to its side and comes to rest; CoM above the surface; not crashed.
- Live: `ComSat Lx` (no legs) on the pad, clamps released at zero throttle: stands (moves < 0.05 m, tilt < 0.5°) for
  10 s. A `DropTest` of `ComSat Lx` onto terrain at 1 m/s: rests with its hull on the terrain, not crashed. `Kerbal X`
  and the rover behave as in plan 105.

## Outcome

- Tests (`HullEveryCraft106Tests`): pod + heat shield landed tilted 20° rights itself to 0.00°, rests 0.727 m, landed,
  not crashed (old code: stuck at 20.00°, "legacy hold: no elements"); hull-only craft on the pad deck moves 0.0000 m,
  tilt 0.000° over 10 s. No existing test moved. `dotnet test`: Data 702/702, Sim 1812/1812. Reader audit: drivable,
  rover view, readouts, wheel-state updates and the probe's contact-surface query all handle zero elements; the facility
  sphere shrink now applies to landed hull-only craft, as for gear craft since 105.
- Live, stock `ComSat Lx` (no legs, 19 hull points): clamp released at zero throttle, CoM moves −0.011 m, then 30 s at
  4.41° with no drift (the craft stands ~4° off vertical from spawn; plan 098's capture shows the same pitch while
  clamped). `DropTest` onto terrain: lifted out from 3.3 m deep to rest 3.575 m above the terrain on 4 hull points,
  landed, not crashed.
