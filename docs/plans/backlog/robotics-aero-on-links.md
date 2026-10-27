# robotics-aero-on-links.md - Engines and joint load on a moving link

**Status:** STUB, velocity items done. Plans 458 and 463 put a moving link's velocity in the lifting-surface and drag-cube flow; plan 682 added it to the body lift, the canopy wind term, a rotor's carrier and the control-surface authority measurement. What is left is the load side, and the owner decided (2026-10-27) to leave it: "in gaming we sometimes cheat a little for performance; it must be fun and not too real". A joint's load stays the vessel's whole specific force acting through the link's mass (plan 449).

## Goal (if ever picked up)

The engines, wings and drag cubes on a link load their own joint at their own points: a swung wing makes lift on the arm, a thruster on a link pushes the link.

## Missing

- Per-part forces handed back so a joint can sum the load of what it carries (the sampler returns totals today). Needs a rule for the joint load (a subtree force sum at each link's mass point, the rest of the craft as reaction) consistent with plan 447's dynamics, and the per-part sum must equal today's totals to the bit (plans 168, 355 regressions).
- Thrust per engine on a link (`ThrusterGroup` is per vessel).
