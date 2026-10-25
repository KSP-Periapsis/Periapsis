# 639: debris never blocks hub warp, a pushed-off booster turns at a plausible rate, a dropped stage collides with the rocket

**Status:** done (owner pre-approved). **Fixes:** three owner reports of 2026-10-24, all about debris. Follows plans 608 (debris tumbling), 631 (no rails warp in an atmosphere) and 090 (separating pieces).

## 1. Warp: "craft in flight" after recovering a vessel that dropped debris

**Cause.** Recovering the controlled vessel with nothing else controllable (`RemoveControlledVessel`) loads the next vessel left in the world as the session's
vessel "as a save would load it". That was debris just inside the atmosphere. In the hub `ClampWarpRate` judged that debris as if it were the flying craft, and plan
631's rule (no rails rate inside an atmosphere) refused every rate: "The craft in flight cannot be warped here".

**Rules (the original's):**

- A vessel that is not the active one and is unloaded (it goes on rails, or the flight is left) inside an atmosphere (below its top), on a path that falls (slower than
  a circular orbit at that radius), is destroyed: `DemoFreePlaySession.DestroyDoomedUnloadedVessels(leavingFlight)`. `leavingFlight` makes every vessel but the controlled one
  count (the bubble is unloaded too) and the controlled one when it is debris; otherwise only vessels outside the physics bubble.
- Called when the hub is entered (`EnterHub`), on every hub warp request and the sun button, and at the start of a powered step when the warp is a rails rate (`StepPowered`).
- Debris that is the session's vessel while the session is frozen (hub, tracking station) never blocks a warp rate (`ClampWarpRate`).
- The controlled vessel's own plan 631 rule is untouched (a craft in the air in the hub still refuses a rails rate).

## 2. Spin: a Thumper pushed off a radial decoupler spun "as if it had very low mass"

**Cause.** Plan 608 turns the piece by `lever x impulse / inertia`. `World.DecouplerSplit` took the inertia from `MomentOfInertia.Compute(parts, com)` with no part
extents: each part a point at its centre. A 7.7 t Thumper (7.84 m long) with the 25 kg decoupler beside it counted as the decoupler alone, about 15 kg m2, against about
27,000 kg m2 for the booster as a solid box. Masses were right (the part masses already carry the propellant, `LiveMassRefresh`) and so were the units (impulse
250 kgf s = 2,452 N s); the missing term was the part's own shape.

**Fix.** `DecouplerSplit` takes `partExtentsByPartName` (the session passes its own) and uses the same shape term the in-flight debris step uses
(`I = sum m r^2 + (1/18) m (a^2 + b^2 + c^2)` per part).

**Plausible bound.** The largest turn a push at the decoupler can give a uniform rod of mass m and length L (the lever at its end, L/2): `omega = J (L/2) / (m L^2 / 12) = 6 J / (m L)`.
For the Thumper (m = 7,675 kg with the decoupler, L = 7.84 m, J = 250 x 9.80665 = 2,452 N s) that is 0.245 rad/s. A decoupler 0.3 m off the booster's centre is the test case.

**Numbers (test fixture, pod + tank + TT-38K + Thumper at 300 km, one stage request):** rate after separation 19.05 rad/s before, 0.0099 rad/s after.
Kerbal X `staging` harness (liquid boosters of 6 parts, pad): largest rate 0.1589 before, 0.1461 rad/s after (the multi-part pieces already had spread masses).

## 3. Collision: a dropped stage met no collider

**Cause.** A freshly separated piece is exempt from the collision with the stack it left (plan 090, so the push at the joint does not shove the pieces apart twice). The
exemption lasted while the two bounding spheres overlapped, which for a rocket is tens of metres: a stage that fell back against the stack was a ghost until it was well clear.

**Fix.** The exemption lasts only while the part boxes themselves touch at the joint. `ResolveUnpackedCollisions` and `ResolveHeldPieceCollisions` compute the box contact first:
a separating piece in contact is skipped, the first step it is not in contact the exemption ends (`EndSeparationExemption`) and it collides like any other piece.
Pieces are in the physics bubble (unpacked) while near, so a badly separated booster that swings back hits the rocket. Cost: the box test runs only for separating pieces
until their exemption ends (a few steps), otherwise as before; no per-part work was added.

## Tests

`DebrisWarpSpinCollision639Tests`: doomed debris (in the air, falling) is destroyed when flight is left, debris above the air or at orbital speed is not; debris left as the session
vessel after a termination does not block a 10,000x rate before or after it is destroyed; a craft in the air in the hub still refuses 100x; the Thumper's rate after separation is under 6 J / (m L);
a stage driven back at the rocket 5 steps after separation (closing 2.6 m/s) reverses (least closing speed -0.39 m/s) instead of passing through.

## Reference launches

Kerbal X `launch`: 3896.50 m, unchanged. CPU Test 600 with a stage every 2 s: 2585.14 m (was 2587.33): the only way debris acts on the primary is a collision, and the pieces of the
staged-off 600-part craft now collide with it once their boxes clear the joint instead of passing through it.
