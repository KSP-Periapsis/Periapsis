# 591 The monolith next to the space centre

**Goal.** Owner report 2026-10-24: the monolith close to the space centre is not drawn. Every monolith and anomaly the data places on the home body is drawn at its place on the ground.

## Diagnosis

- The home body's placed objects (plan 346, `SurfaceObjectNodes`) all build: `Monolith00`, `Monolith01`, `Monolith02`, `UFO`, the dishes, `Anniversary1/2`, the islands, the mobile pads and `KSC2` (17 of 17 in the harness log). `Randolith` is left out on purpose: it stands on `Monolith02`'s spot (docs/17 section 13, the vector is byte-identical), so one is drawn. Nothing is skipped ("no place", "did not resolve", "failed").
- The monolith near the space centre is none of those records. It is `monolith00`, a plain child of the space centre's scene object (docs/17 section 5.3: (320.407, 15.21554, 2088.94), scale 8, a real mesh). It has no facility component, so `FacilityCatalogue` never listed it, `SpaceCentreNodes` draws roster nodes only, and `SurfaceObjectNodes.Wanted` leaves the `KSC` record out (the site node owns it). No code drew it.
- Its authored height is in the plateau's numbers (the site's ground plane is y = 24.8). 2 km north the terrain is the natural one: with the authored y the origin stood 9.6 m into the ground.

## Change

- `FacilitySiteSource.Props`: the plain props that hang directly under the `KSC` scene object (`monolith00`), with their own transform.
- `SpaceCentreNodes.StepProps`: builds them once the roster is done, under the site node (so they follow the site), one per call under the frame budget. `PropLocalY` lets the head put the origin on the ground.
- `Boot`: sets the origin's site-local height so it stands the `KSC` record's small length (3.08 m, docs/17 section 13.4, the lift of an object's origin over the ground) above the drawn ground, and logs each prop's height over the ground.
- `SurfaceObjectsCheck`: a `ksc-monolith` view (`PERIAPSIS_SURFACE_VIEWS=ksc-monolith`) from 60 m away.

Not done: the prop has no collision shape (the roster's collision world is built from roster nodes).

## Outcome

- Log: `site prop 'monolith00': origin 71.52 m above the datum, ground there 68.43 m, origin 3.08 m over the ground` (was 9.63 m under with the authored height).
- Normal-quality picture: `surface-ksc-monolith.png` from `-harness surface-objects` with `PERIAPSIS_SURFACE_VIEWS=ksc-monolith`: the slab stands on the grass.
