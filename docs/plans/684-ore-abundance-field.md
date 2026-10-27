# 684: a seeded ore abundance field

**Status:** done (owner decision 2026-10-27). Follows plan 208 (drills), plan 394 and the research in `docs/25` §11 (Q-25-abundance).

## Problem

`DemoFreePlaySession.AbundanceAt` returned one value per body (the midpoint of `MinAbundance` and `MaxAbundance`), so a drill found the same
ore everywhere on a body. The install stores a per-save `GameSeed` and the distribution numbers and nothing that joins them (`docs/25` §11).

## What this plan fixes by data, and what is the owner's design

**From the install `[C]`/`[P]` (docs/25 §11.7):** the seed lives at `SCENARIO name = ResourceScenario / RESOURCE_SETTINGS / GameSeed`, an integer per
game (`MaxDeltaTime = 21600` and `ROCMissionSeed` sit beside it); `PresenceChance = 0` or `MaxAbundance = 0` means none anywhere on that body; values lie
in `MinAbundance`..`MaxAbundance` percent (stock `Ore` 1..15), kept as a fraction (shown x100); a drill with a `HarvestThreshold` makes nothing below it
and the install's text is "Insufficient resource abundance - need at least <<1>>%" (`#autoLOC_6001069`).

**Owner design `[H]`, to be refitted from the Q-25 readings later (all in `sim/Resources/ResourceAbundanceField.cs`, class `Design`):**
- The noise function: smooth three-dimensional value noise over the body-fixed unit vector (so no seam at the poles or the date line), three octaves,
  quintic fade, integer hash of (seed, body name, resource name, lattice cell).
- `Dispersal` is the lattice frequency: `max(0.5, Dispersal)` cells per body radius for the lowest octave (stock 3: features a few hundred km across,
  down to a few tens of km at the top octave).
- `Variance` is how much of the Min..Max span the noise uses: 50 (stock) uses all of it, 0 gives the midpoint everywhere, above 50 saturates at the ends.
  A fixed contrast of 1.7 about the middle is applied because summed value noise bunches near the middle.
- `PresenceChance` under 100 is one deterministic roll per (seed, body, resource) for whether the body has the resource at all (stock never uses it).
- The difficulty `ResourceAbundance` is a plain multiplier on the field `[H]` (stored in `game.json` as `resourceAbundance`, default 1, no option row).

## Changes

- `data/Parts/ResourceAbundanceData.cs`: the table keeps the whole distribution (`AbundanceDistribution`: presence, min, max, variance, dispersal);
  `TryGetDistribution`; `Fraction` (midpoint, kept for tools) is 0 where the distribution says none.
- `sim/Resources/ResourceAbundanceField.cs`: `FractionAt` / `FractionAtLatLon` / `IsPresent` / `NewSeed`.
- `sim/Resources/ResourceScenarioNode.cs`: the scenario node (read, create). `World.ResourceScenario` keeps the node whole, read from file scope or a
  `GAME` node, written beside the tech state; `FlightResume` hands it to the session.
- `sim/Presentation/DemoFreePlaySession.Abundance.cs`: `ResourceSeed` (a new game gets a random one on first ask and keeps it in the save),
  `SetResourceSeed`, `LoadResourceScenario`, `AbundanceAt` (the vessel's body-fixed direction, cached while it sits still, difficulty multiplier applied),
  `AbundanceAtLatLon`, `BelowThresholdText`.
- Drills: `SetDrill` posts the install's threshold text when a drill is switched on where the ground is below its threshold (the step already makes
  nothing below it); the part window's drill row shows the field's value in percent and, below the threshold, "insufficient abundance - need at least X%".
  `DrillStatus` carries `HarvestThreshold`.

## Tests

`Abundance684Tests` (determinism, range and use of the span, variance, zero bodies, presence roll, no seam at poles or date line, table keys, scenario
round-trip with every key, seed made for a new game and carried by a save), plus drill tests in `Harvesting208Tests` (threshold refusal and message,
difficulty multiplier, same seed same value). The existing drill fixtures now use a flat 8 % (min = max) so their arithmetic stays exact.

Not photographed: the part window row is the existing drill line with a different number (the text is unit-tested); no harness scenario lands a drill craft.

## Left

A scanner (what a part reveals and from where; docs/25 §11.4) and an overlay map are not part of this plan.
