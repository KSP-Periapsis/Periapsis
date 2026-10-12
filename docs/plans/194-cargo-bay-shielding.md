# 194-cargo-bay-shielding.md — Parts inside a closed cargo or service bay are shielded

**Status:** DONE (2026-10-12). Parts inside a closed bay are shielded (drag, lift, convective heating); the Dynawing carries the only stock payload.
**Branch:** `194-cargo-bay-shielding`
**From backlog:** `cargo-bay-shielding` (stub written by plan 193).

## Goal

A part inside a closed bay makes no drag or lift and takes no convective heating, as a payload inside a closed
fairing does (plan 131). Opening the bay exposes it. Stock planes and shuttles with payloads in Mk2/Mk3 bays fly
cleaner with the bay closed.

## Data (plan 193 census)

8 stock parts carry `ModuleCargoBay`. Keys: `DeployModuleIndex` (which `ModuleAnimateGeneric` drives it),
`closedPosition` (the animation time at which the bay is closed: 0 for `ServiceBay_125/250_v2`, 1 for the Mk2/Mk3 bays
and `mk3CargoRamp`), `lookupRadius` (0.9 to 5.25 m), `partTypeName`. The Mk2/Mk3 bays also carry
`nodeOuterForeID/AftID` and `nodeInnerForeID/AftID`. Plan 193 gives each bay a deploy fraction equal to the animation
time.

## Solution

1. **Closed.** A bay is closed when its fraction is within 0.01 of `closedPosition`; any other fraction counts as open
   `[H]`: the data gives the closed end, not how far the doors must move to expose a part.
2. **Inside `[H]`.** A part is inside a bay when every corner of its drag-cube box (the boxes plan 095 / 131 use) lies
   within the bay's closed-state cube box (centre/extent of the cube at `closedPosition`: `A` for 1, `B` for 0), with a
   small margin, and within `lookupRadius` of the bay's cube centre. The bay itself, and parts attached to it on an
   outer node (`nodeOuterForeID`/`AftID`), are never inside. A part inside a fairing and a bay counts once. The set is
   recomputed when the assembly changes and cached otherwise. Open (the bay's open/closed state) is checked each step.
3. **Shielding.** Same path as plan 131: enclosed parts join `VesselDragOcclusion.ShieldedParts` (zero cube drag,
   lift, body lift) and get convective exposure 0; conduction stays.
4. **Readout.** Harness `DescribeCargoBays()`: per bay, closed/open, fraction, `closedPosition`, and the enclosed part
   ids.

## Verification

- Unit: a fixture bay with one part inside and one outside its box: shielded while closed, not when open; a part on
  an outer node is never inside; `closedPosition` 0 and 1 both work.
- Live: `Mallard` and other stock craft with bays. `DescribeCargoBays` lists the enclosed parts (check by eye in a
  capture that they sit inside). The whole-craft cube drag (`AeroNetAt`) drops by their drag with the bay closed and
  returns when it is open.

## Outcome

- 10 bays in the corpus, not 8: the v1 `ServiceBay_125`/`250` also carry the module. Parts with `ModuleCargoBay` but no
  animation (fairing bases, service modules) are not bays.
- **Two live corrections to the enclosure rule.** Each was a false positive that would have cost a stock plane lift
  or drag:
  1. The first rule treated a cube-less part as a point at its origin. On the `M3X Kylon` the main wings (with elevons,
     gear and airbrakes on them) read as inside its Mk3 bay. Lifting surfaces have no cube and attach at the hull. Now a
     part without a cube is never inside.
  2. With a 0.1 m outward margin the `Mallard`'s hull-mounted `airbrake1` pair (renderer bounds 1.47–1.70 m from the axis,
     bay skin at 1.66 m) read as inside. Now the sides are inset by 0.1 m. The long axis keeps the outward margin, so a
     payload on the inner nodes still counts.
- After both: over 59 stock craft, 17 bays on 9 craft, **1 bay with a payload** (`Dynawing`, 29 parts: its satellite).
  Kylon, Mallard, Atlas, Transtar, Hermes, Stearwing, Learstar and Stork bays enclose nothing.
- Live, `Dynawing` at 150 m/s, 500 m: bay closed, 29 inside, cube drag 205,239 N; open (fraction 0 after 5 s), cube drag
  279,331 N. The exposed payload and doors add 74 kN.
- Unit: `CargoBayShielding194Tests` 24 (21 + 3 pinning the two corrections). Suite: Data 749, Sim 2155.
