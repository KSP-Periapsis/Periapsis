# 012-surface-landing.md — Come back down without falling through the planet

## Goal

After a launch (plan 011), cut engines, fall back toward the home body, and stop on the surface
instead of passing through it. A gentle arrival parks the craft on the dirt (or on the water)
and carries it with the planet's spin, the same way the pad already does. A fast arrival is a
crash, not a bounce off a Unity mesh. The overlay's altitude number matches what you see: height
above the thing you would hit, not height above the ocean when you are standing on a coastal
plateau.

## Problem

**Flight has no ground.** The vessel is integrated in `sim/` (`μ/r²` + thrust). It is not a
Unity `Rigidbody`. Body and craft display meshes strip or ignore colliders. The home body's
leftover primitive `SphereCollider` is unused and is at display scale anyway. Surface mode (`G`)
has a `MeshCollider`, but that is a separate 1:1 walking view, not the flight loop.

**The pad floor does not generalise.** `DemoFreePlaySession.StickToPad` only holds the vessel at
the launch-site radius. Once you leave that deck, nothing ever pins `r` again. A return from
orbit falls through the planet.

**"140 m above ground" on the pad is the water datum.** Overlay `alt` was `|r| − R` (equatorial
radius = the water sphere). The height map at the space centre is a coastal plateau well above
sea level; the pad deck sits ~25 m above that dirt (`17` §7.2). The HUD was adding those
together and calling the sum "altitude," so the pad looked 140 m up when it was really ~25 m
above the plateau and ~140 m above the ocean. Contact for radar and for landing must be
**dry ground or sea level, whichever is higher** — never the seabed (the 1-byte map goes
hundreds of metres below `R` over the ocean).

## Decisions

- **No Unity collider on the planet for flight.** Landing is a `sim/` contact test against
  `SurfaceQuery.ContactRadius` (already added: `max(R, R + elevation)`). Same source the
  quadsphere uses for displacement.
- **Reuse the pad hold, don't invent a second one.** Generalise "stuck to a body-fixed point
  with `ω × r`" from the launch pad to whatever lat/lon you hit. The pad stays a spawn marker,
  not the only floor in the universe.
- **Surface-relative speed decides land vs crash.** Inertial `|v|` is wrong on a rotating body
  (the pad already sits at ~175 m/s). Use `|v − ω × r|`. Below a named threshold → park.
  Above it → crash (session-visible, no wreck system this plan).
- **Water is a contact surface at `R`.** Hitting the ocean parks (or crashes) at sea level, not
  at the under-water height-map floor.
- **70 km "reached space" stays sea-level.** That datum is the original game's Karman line
  equivalent; do not retie it to radar altitude.
- **S6 close-up Factor and landed-camera up stay out of scope** (plan 011 Future Enhancements
  5–6). A landed craft may still be a speck up close.

## Solution

### 1. Radar vs sea-level altitude (started on this branch)

`DemoFreePlaySession` keeps the elevation sampler and exposes both altitudes. Overlay shows
`alt` as radar (above contact) and `asl` when they differ. That is the pad-height readout fix:
on the deck you should see ~25 m `alt` and ~140 m `asl`, not a single 140 m that looks like a
hover.

### 2. Contact test each physics step

After a powered/coast step, if `|r|` has crossed `ContactRadius` at the current body-fixed
lat/lon (inertial → `FromInertial` → `ToSpherical`), clamp to that radius along the same ray.

### 3. Land or crash from surface-relative speed

If `|v − ω × r|` is below the land threshold, enter the same parked state the pad uses: pin
position, set `v = ω × r`, carry attitude with the spin, refuse Kepler handoff, hide the fake
orbit line. If the relative speed is above the threshold, crash: stop integrating that vessel
as a flyer (clear throttle, mark the session so the overlay can say so). No part-scatter this
plan.

### 4. Rails warp toward the surface

A Kepler coast that would go below contact this step must not tunnel through. Intercept at the
contact radius and run the same land/crash test. Do not `DropPhysicsToRails` a parked landed
vessel (pad already does this).

### 5. Overlay

Radar `alt`, sea-level `asl` when they differ, and a landed / crashed label. Ap/Pe stay
sea-level (orbital). "Reached space" stays 70 km `asl`.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Bodies/SurfaceQuery.cs` | Modify | `ContactRadius` (land or water) — already on this branch |
| `sim/Frames/BodyFixedFrame.cs` | Modify | `FromInertial` — already on this branch |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Generalise pad hold to any contact; land vs crash; radar altitudes |
| `tests/Periapsis.Sim.Tests/SurfaceQueryTests.cs` | Modify | ContactRadius land vs sea — already on this branch |
| `tests/Periapsis.Sim.Tests/DemoFreePlaySessionFlightTests.cs` | Modify | Soft landing parks; fast impact crashes; warp does not tunnel |
| `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` | Modify | Radar `alt` + `asl`; landed / crashed — radar split already on this branch |
| `unity/Assets/Periapsis/Scripts/PlaceholderRenderer.cs` | Modify | Attach landed (not only pad-rest) to the body mesh |

## Implementation Order

1. Finish radar/contact helpers and overlay (this branch's first slice) so the pad's "140 m"
   is understood before anyone lands.
2. Generalise `StickToPad` into a contact hold used for any lat/lon, including water at `R`.
3. Land vs crash from surface-relative speed; rails intercept so warp cannot skip the surface.
4. Overlay labels + mesh attach for a landed (non-pad) craft.
5. Manual: leave the pad, hop, land; deorbit from ~80 km and survive; deorbit fast and crash.

## Verification

### Sim tests

- `ContactRadius` is `R + E` when `E > 0`, and `R` when `E < 0`.
- Pad radar altitude equals deck height (~25 m), not sea-level (~140 m), against a synthetic plateau.
- A physics hop that comes back down with low relative speed parks at contact with `v = ω × r`.
- The same hop at high relative speed crashes and does not resume Kepler below ground.
- Rails warp of a suborbital arc stops at contact instead of appearing on the far side.
- Existing pad-rest, spin-carry, and orbit-spawn tests still pass.

### Manual (Editor)

1. On the pad: overlay `alt` ~ deck height, `asl` ~ plateau + deck; craft still on the dirt, not
   in the water.
2. Short hop, engines off: settle back on the plateau, still co-rotating.
3. From a low orbit, gentle deorbit: park on land or water, no pass-through.
4. Steep deorbit: crash label, no underground Kepler.
5. Pad launch to orbit still works (plan 011 regression).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Height-map absolute scale is still the plan 006 underestimate | Low | Same formula as the visual mesh, so craft and dirt agree even if both are off real peaks |
| Crash with no wreck looks abrupt | Low | Overlay label is enough; wrecks are a later plan |
| Water landing with no splash | Low | Contact at `R` is the physical floor; FX later |
| 16-bit KSC decal not applied | Low | Global map is what the quadsphere uses; pad and lander stay consistent with that mesh |

## Future Enhancements

1. Wreck / breakup on crash.
2. Splash FX and buoyancy.
3. 16-bit launch-site decals (`14` §7.14.6) so the space-centre plateau matches the original flatten.
4. Walk out of a landed craft (plan 007 leftover).
5. S6 close-up Factor and landed-camera up (plan 011 leftover).
