# CommNet 03: link range, signal strength and the path graph

**Status:** DONE (2026-10-20), plan 428 (with step 04). Every formula is a `[H]`; the record is `docs/38` section 7; the observations needed are items 8 to 12 there.

**Size:** L. **Depends on:** 01, 02. **Ships:** the solver: for every vessel, the best multi-hop path to a ground station with a signal strength. Headless; no occlusion yet (04) and no effects yet (05).

## Goal

Given vessels with antennas and the ground stations, compute which vessels can reach home, by which relay chain, and how strong the signal is. This is the pure function every later step uses.

## What exists to build on

Step 01 antenna summaries, step 02 stations and positions, `sim/Orbit` and `sim/World` for vessel positions at a time, vessel types (Relay is a type but has no meaning yet), `VesselListEntry` (tracking station).

## Data to decode

None new; all constants here are [VERIFY] and live in the tuning table.

## New shared sim rules (all formulas [VERIFY] against the original)

1. **Link range between two nodes** a and b: the geometric mean of their powers, `range = sqrt(Pa x Pb)`. A link needs both ends to have power. Which power counts at each end depends on the end's role: a vessel's direct antenna can only talk to a node whose reception is possible, i.e. **a vessel may only be the far end of a link to a relay or station**; two vessels link to each other only through **relay** antennas on both (direct antennas reach only a relay or a ground station). Ground stations act as relays.
2. **Signal strength of a link** at distance d: zero at d >= range, one at d = 0. Candidate: `s = 1 - d/range` possibly eased (the original smooths the curve: candidate `s = 3x^2 - 2x^3` with `x = 1 - d/range`). Pick the linear form first, switch on observation.
3. **Path strength:** the path's strength is the product of its link strengths [VERIFY: could be the minimum or an average]; the connection reports the best path to **any** ground station, found by Dijkstra on cost `1 - s` or `-log s` (choose the same as the original's shortest-path-first by the path's best signal; with the product rule, `-log s` is exact).
4. **Combined power:** from step 01; for the receiving end the relay set also combines. A vessel's direct power is its combined direct group, relay power its combined relay group.
5. **Connected vs reaching home:** a connection is "home" only if the path ends at a station; a vessel in a relay-only cluster without a path to a station is not connected (but forms a local link group, kept for display).
6. **Update cadence and cost:** O(V^2) pair tests, V up to a few dozen: fine at 1 Hz; prune pairs by a quick range upper bound `sqrt(Pa x Pb) < d`. Cache between solves keyed on time step.
7. **Debris and non-craft vessels** (flags, EVA crew figures) are never nodes; an EVA crew member has a short internal antenna **[VERIFY]** or none (they depend on their parent).
8. Output: `Connection(vesselId, connected, signalStrength, path[], pathDistances[], bottleneckLink)`.

## UI

Debug window: for the controlled vessel, the path as text ("probe -> relay 3 -> home station, strength 0.62"), a list of all connected vessels. Real UI is step 07.

## Save format

None. The network is recomputed on load.

## Verification

Unit with hand-solved geometry: one vessel and one station at half range gives strength 0.5 (linear rule); two relays in a line each at half range, the path strength is the product; a vessel that cannot reach the station directly but can through a relay; a vessel out of range of anything is unconnected; two direct-only vessels never link to each other; the best of two paths is chosen. Property test: adding an antenna never reduces strength. Harness: place a relay at a known distance and read the numbers.

## Risks

The formulas are the heart of the feature and [VERIFY] all: calibrate with three owner observations (below) and keep the functions swappable. Numerical size: powers reach 1e11 and distances 1e11; use doubles and compare squared where possible.

## Owner observations needed

[VERIFY] With a known antenna set and distance in the original: the displayed signal strength (and the link range) for one vessel to a station, then for a vessel via one relay; whether two direct antennas on two vessels link; the signal at the range edge (does it drop to 0 or to a small positive cut-off).
