# 1360: transfer liquid fuel and oxidizer together

**Owner, 2026-11-01:** the transfer window makes the player pick liquid fuel or oxidizer; both should move at once, at exactly the same rate.

## Decision (owner, same day)
A combined "LF + Ox" choice moves both in the perfect mixing ratio (stock 0.9 : 1.1 by units), not 50/50. The ratio is not hard-coded: it is the proportion of the source part's movable tank capacities of the two resources, which is the config's tank fill proportion.

## Design
- `ResourceTransfer.Combined` (`"LiquidFuel+Oxidizer"`) is a pseudo-resource. `MovableResources` lists it when a part has movable tanks of both. `Held` sums both for it.
- `CombinedShares(inventory, from)` gives the two fractions (sum 1); null when the source lacks movable capacity of either (a NoFlow tank counts as absent).
- `CombinedLimit(inventory, from, to)` is the most total units that can move: the least over both resources of `min(source holds, destination room) / share`. `Move` moves `min(units, limit)` split by the shares, so neither overshoots and both stop at the same moment. `Step` is done when the limit is zero.
- Rules unchanged (`ResourceTransferRules`, crossfeed, gate). Session: partners must hold both; the refusal reads the combined limit; starting a combined transfer replaces running single LF/Ox transfers and the reverse.
- UI: a segmented button "LF + Ox" beside the single choices when the part holds both. Rate is total units/s.

Task doc: `1360-transfer-fuel-and-oxidizer-task.md`.
