# Plan 1092: a captured comet keeps its tail away from the star

**Problem.** `CometNodes` took the comet's position about the body its orbit is about as the "away" direction and as the distance for the effect start, so a comet on an orbit about a planet had its tail pointing away from the planet and the start distance read near zero.

**Fix.** `CometStarFrame.AboutStar` (sim/SpaceObjects/CometVfx.cs) adds the state of the orbit's body and of each parent about its own parent, up to the root; `CometNodes` uses that state for the direction and the star distance, and keeps the local body's gravity and speed for the gravity fade.

**Check.** `CometTests.A_comet_captured_by_a_planet_is_placed_about_the_star_by_adding_the_planets_own_position`; harness `comets` gains a `captured` step: a comet on an orbit about the home body at the same place, tail within 1 degree of away-from-star (0 degrees; it would be 89.85 degrees off drawn away from the body). No new screenshot.

**Left (stub):** geysers and near dust, load-range overrides, weighted ion colours, comet contracts (contracts agent).
