# 115-wheels-on-facility-roofs.md — Wheels and legs ride building roofs

**Status:** DONE (2026-10-10). Wheels and legs stand and drive on building roofs. A craft whose surface disappears
(off a roof edge, or a support report clearing) falls instead of snapping to the terrain.
**Branch:** `115-wheels-on-facility-roofs`
**Picks up:** backlog `wheels-on-facility-roofs.md` (stub deleted; its history is in git).

## Goal

A rover or a lander set down on a space-centre building roof stands on its wheels or legs, with suspension and grip,
as it does on the runway. It can drive across the roof, and off the edge it falls.

## Problem (measured on main, 2026-10-10)

Stock `Crater Crawler`, dropped from 3 m above `MissionControl` (`PlaceOverFacility`):

| Readout | Value |
|---|---|
| `DescribeContacts` | `drivable=no`, loaded 0/10, every wheel `contact=no ... on none`, total load 0 N against a weight of 124 kN |
| `Describe` | resting surface 600085.078 m "(on a facility)", from `col_model_control_exterior_main_v30`, 1.845 m below the root |

So the craft is held rigidly by the plan 044 support surface, and its wheels see nothing.

The same craft on the runway has 10/10 wheels loaded, `on col_End09_Mesh`, total load 123.6 kN.

Cause, in `VesselCollisionProbe`:
- `QueryContactSurfaces` / `TryNearestGroundHit` accept only colliders tagged `FacilityGroundSurface`
  (runway slabs, aprons, plan 069). The comment says "walls and roofs are not wheel surfaces", but walls are already
  rejected by the normal test (`supportMinNormalDotUp`).
- `QuerySupportSurface` reports the roof as a rigid resting surface.
- The sweep treats the roof as an obstacle.

`PreferredGroundProbe` already prefers an authored plane that is nearer than the terrain, so a roof plane 20 m above
the terrain would win per element.

## Solution

1. **Wheel rays see roofs.** `TryNearestGroundHit` accepts any facility collider whose hit normal faces up enough
   (the existing `supportMinNormalDotUp` test), not only ground-tagged ones.
2. **The roof is ground while the craft stands on it.** When a wheel or leg reports a hit on a non-ground collider,
   that collider counts as ground for this craft, as ground-tagged ones do now:
   - the rigid sweep skips it;
   - the support cast does not report it as a resting surface.

   The wheels hold the craft. Find exactly how the session switches between "resting on a facility" and wheel
   contact (`ConsumePendingFacilityContacts`, `_standingOnPadDeck`, `IsLanded`, the drivable gate), and make the
   roof take the wheel path.
3. **Hull points on a roof.** The hull contact points (plans 105/106) probe the terrain heightfield and the pad deck,
   so on a roof they would see ground 20 m down. While the craft stands on a roof, the hull points must use the roof
   plane too, or a tipped rover falls through. Feed them the same roof plane (the support cast's hit, as a bounded
   plane) as a preferred probe.
4. **Leaving the roof.** Past the edge the wheel rays find nothing on the roof, so the terrain takes over and the
   craft falls under gravity. The fall must not register as a crash unless the impact is real.

## Verification

Live, harness (`PlaceOverFacility`, `DescribeContacts`, `Describe`; add a `DriveReport` if driving is not already
scriptable):

| Scene | Expected |
|---|---|
| `Crater Crawler` dropped 3 m onto `MissionControl` | Loaded 10/10, drivable, total load ≈ weight, compression comparable to the runway |
| Drive forward a few metres on the roof | Moves with grip; no sinking, no bounce |
| Drive off the roof edge | Falls to the ground below; lands on the wheels or is damaged in proportion |
| Runway and pad | Unchanged (`DescribeContacts` as before) |
| A craft without wheels on a roof | Still rests on the roof (plan 044 path) |

## Outcome

- **Rest path (implementer).** The support cast reported the roof as `_restingSurfaceRadiusMetres`, and
  `TryApplyGroundContact`'s "on a roof" exit then handed the craft to the legacy `ApplySurfaceHold`, which pins it
  rigidly. The wheel solver never ran. The wheel rays also accepted only ground-tagged colliders.
- **Fix.**
  - `ReportRoofPlane` (session): a wheel's hit on a non-ground, up-facing facility collider is a roof plane. While
    current, it bypasses the roof exit and lifts the contact radius to the roof. It stands in for elements with no
    report of their own, and the hull points get it as a preferred bounded plane.
  - The probe now runs the wheel rays first. The sweep and the support cast skip the colliders the wheels stand on.
- **Found live and fixed: off the edge, the craft snapped to the ground.** At the VAB edge (110 m) the rover was 108 m
  lower 3.1 s later, still landed, with no impact. The cause: the range gate returned without clearing `IsLanded`, and
  the legacy hold pinned the craft to the terrain. Now the range gate releases a landed craft (`ReleaseLanded`), and the
  legacy hold does too when the craft is more than `LandedDetachMetres` (2 m) above its contact radius.
- **Tests.** `RoofWheels115Tests` has 8 tests (stand, drive, no report falls, null report releases, hull on roof, rigid
  rest kept, the edge fall, and a no-wheel release). `dotnet test`: Data 706, Sim 1864.
- **Live checks (stock `Crater Crawler`).**

  | Scene | Result |
  |---|---|
  | `VehicleAssemblyBuilding` roof | 10/10 loaded on `col_model_vab_exterior_main_v30`; compression 2.4/125 mm, same as the runway; drove 25 m (peak 7.3 m/s, tilt 0°, no impacts) |
  | `SpaceplaneHangar` roof (barrel vault) | 10/10 loaded; driving on, it slid down the vault, tipped to 60° and came down beside the building: landed, not crashed, peak impact 6.1 m/s |
  | VAB edge (after the fix) | Fell (peak 35 m/s); impact recorded at 21.3 m/s; the parts' tolerance held |
  | `MissionControl` | Roof narrower than the rover: 4/10 wheels on it, carrying the whole weight on the middle pairs |
  | Runway | Unchanged: 10/10 on `col_End09_Mesh`, total load 123.6 kN against a weight of 124.3 kN |
  | Pad (`Kerbal X`) | Rests latched; staging and lift-off normal |

- **Found, not fixed.** A craft held 4.9 m up at the Administration building, the same on main.
  - **Correction (plan 116).** At first this was read as a stale plan 044 rest. The census behind that reading cast
    along the wrong up axis. The craft is actually balanced on the building's parapet wall.
  - **The real gap.** The rigid rest has no tipping (see known-bugs).
