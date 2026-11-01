# Plan 1091: a held comet breaks up in air

**Owner request, 2026-11-01** (remainder of `backlog/asteroid-comet-vessels.md`, after plan 1090). Numbers: `COMET_MANAGER` `fragment*` keys (docs/41 section 2.4).

**Design.** `CometBreakup` (sim/SpaceObjects): the install's pressure (10 kPa), fragment count (3 to 5), class step (1 to 2), offset (2 radii), angle (22.5 degrees) and safe time (3 to 20 s) as constants `[C]`; the combination is `[H]`. `DemoFreePlaySession.StepCometBreakup` (from the air step beside the deployable breakage) counts the seconds a held comet spends at or above the pressure and calls `BreakUpHeldComet`, which releases it through the normal grapple release and replaces the released comet by its pieces on orbits about the body (a piece below class E is a rock). Only a held comet can be in air here, so a comet that is not held never breaks.

**Check.** `Asteroids697Tests.A_held_comet_that_breaks_up_leaves_the_craft_as_smaller_pieces_on_their_own_orbits` and the constants test. No head change, so no harness run.

**Left (stub):** geysers and near dust, load-range overrides, weighted ion colours, a comet captured into a sphere of influence, comet contracts (contracts agent).
