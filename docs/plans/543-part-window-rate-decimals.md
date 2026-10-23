# 543 - Part window charge rates in two decimals

**Problem (owner, 2026-10-23):** an alternator line printed a long fraction (`{0:0.00###}`).
**Decision (owner):** two decimals for rates, units unchanged.

**Change:** `PartWindowModel.RateText` is the one two-decimal formatter; `PowerLineText` (alternator, RTG, command draws) and
`HibernationText` use it. The engine, sun, converter, drill and servo-power lines already used `0.00`. Ore and converter resource
rates (`/s` of a resource, three or four decimals) are left alone: they are small amounts that two decimals would print as 0.00.

**Test:** `Alternator_and_power_line_rates_show_two_decimals_plan543`; the hibernation assertion now reads `0.01 EC/s`.

## Outcome
Done; see the commit.
