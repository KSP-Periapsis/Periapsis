# 161-landed-switch-back.md — switching back to a landed craft brings it back landed

**Status:** DONE, uncommitted (2026-10-10)
**Branch:** `161-landed-switch-back`

## Found (harness, right after plan 160)

`Two-Stage Lander` landed on body 6 (`PoweredLandingReport`), capsule on the home pad as the other vessel.
`SwitchTo(1)` (to the capsule) then `SwitchTo(1)` (back to the lander), CoM height / ground speed of the lander:

| Case | CoM above contact | ground speed |
|---|---|---|
| before switching | 2.348 m | 0.000 m/s |
| back immediately | 2.348 m | **566.392 m/s** (= circular speed at that radius) |
| +3 s | 98.5 m | 566.4 m/s |
| away 20 s at 1×, back | 50.3 m | 566.4 m/s |
| away 200 s at 10×, back | 646 m | 566.4 m/s |
| away 600 s at 100×, back (first run) | **−818 m** (underground), tilt 92° | — |

The returning primary gets the velocity of a circular orbit through its position. Suspects: `ApplyLoadedVesselState`
takes the `vessel.OnRails` branch (`FlightSession.FromRails`) for a vessel spawned on rails whose `OnRails` flag was
never cleared, skipping plan 160's `sit = LANDED` surface-velocity restore; and/or the record the outgoing landed
primary leaves in `World` is `CraftSpawn.CircularBookkeepingAt` (the live quicksave also showed `SMA` = radius,
`ECC` ≈ 0 for it).

Also seen: the capsule standing on the home pad lost a part (3 → 2) during the 600 s ×100 warp while it was the
primary (`legacy hold: no elements`). Separate; record what you find.

## Change

Mechanism: a craft at rest on a body that turns very slowly has a surface state with e within 1e-10 of 1.
`TwoBody.ElementsFromState` rejects it ("Bound state with e >= 1-eps"), so (a) `TryLandedRails` threw out of
`SetLandedBodyFixed` when switching away, and (b) wherever the guarded paths fell back, the record was
`CircularBookkeepingAt` (SMA = radius, ECC ~ 0): right position, orbital speed. `LandedRailsFromPhysics` (plan 160)
returned null for the same reason, which is why the quicksave still wrote the circular ORBIT. Switching back took the
record's velocity (566 m/s). The 600 s x100 underground case is the same hold-by-record defect (the record, not the
body-fixed point, set the position). Not reproduced: the exact live numbers; the unit bodies reproduce the throw and
the circular fallback at rotPeriod 1e12.

Fix (Plan 161): `World.TryLandedRails` returns null when the surface state cannot be elementised;
`SwitchControlTo` restores a held craft from its body-fixed point (position at the current UT, surface velocity) and
not from its record. The quicksave keeps the circular record for such a body but `sit = LANDED` (plan 160) restores it.

## Outcome

`LandedSwitchBack161Tests` (30 cases: slow / home / moon / moon-with-pad-capsule / near-static body, started on
rails or not, switch back now / after 20 s / after warp): 3 fail before (the throw), all pass after. Plan 160 gained a
near-static save/load case. Suite: 736 data + 2078 sim pass; plugins synced. Capsule part loss during warp
(`legacy hold: no elements`): not investigated.

## Live check (after the fix)

Same sequence: before 2.348 m / 0.000 m/s; back immediately 2.348 / 0.000; +3 s 2.348 / 0.000; away 20 s 2.348 /
0.000; away 600 s at ×100, back and +5 s: **2.348 m, 0.000 m/s, landed, 4/4 legs loaded**. The capsule kept 3/3 parts
through the ×100 warp this time; the earlier part loss did not reproduce (not filed until it does).
