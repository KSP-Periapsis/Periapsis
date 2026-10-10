# 131-fairing-aero-shell.md — Payload fairings shield what is inside them

**Status:** DONE (2026-10-10). Fairings shield their payload and drag as a shell until deployed. The stock Ariane 5
still tumbles at max Q (known-bugs); the fairing was not the whole cause.
**Branch:** `131-fairing-aero-shell`

## Goal

A rocket with a payload fairing flies like one: the parts inside the fairing make no drag, lift or heating, and the
fairing makes the drag of its own smooth shell. Deploying the fairing (its stage, or its action) removes the shell, and
the payload meets the air.

## Problem (measured, plan 128 harness)

The stock `Ariane 5` tumbles at max Q and crashes:
- `AscentToOrbitReport(80000, 80, 12)`: at 41 s (6.5 km, 31.7 kPa) navball pitch 82.6°; at 51 s 14.6°; at 61 s −42°;
  crashed at 220 s.
- Its upper stage's Poodle engine, which sits under the payload fairing, is the hottest part, with **5.91 m² exposed**
  to the flow.

`fairingSize2` carries `ModuleProceduralFairing`. In the craft file the module stores the shell's profile as `XSECTION`
nodes (`h` height above the fairing base, `r` radius; the Ariane's first is `h = 0, r = 1.25`), plus `nArcs`,
`useClamshell` and `ejectionForce`. The sim does not read it. Every part inside the fairing is sampled as bare, and drag
far ahead of the centre of mass makes the stack aerodynamically unstable.

## Solution

1. **Data.** Parse the craft part's `ModuleProceduralFairing` `XSECTION` list (h, r) into a `FairingShell` on the
   assembly part. Census the stock craft files (corpus-guarded): how many have fairings, and the profile ranges. The
   shell's axis is the fairing part's +Y (assembly frame); the profile is the list's (h, r) in metres. Check the axis
   sign against a craft where the payload is above the base.
2. **Enclosure.** A part is inside when its drag-cube box (plan 095 boxes) lies within the body of revolution: for each
   box corner, its height above the base within [0, h_max] and its radial distance within r(h), interpolated. Allow a
   small margin [H]. The fairing part itself is not enclosed. Compute the set once per assembly and fairing state.
3. **Shielding.** Enclosed parts get zero drag, lift and body lift (through `VesselDragOcclusion`: full occlusion for
   them) and zero convective heating (exposure 0); their conduction stays.
4. **Shell drag.** While closed, the fairing part samples a synthesized drag cube built from the profile [H]:
   - axial faces: frontal area π·r_max²; the top face's coefficient from the profile's taper (a pointed shell low, a
     blunt one higher; state the rule);
   - side faces: the profile's projected side area;
   - the bottom face: occluded by what is below, as now.

   It replaces the part's own cube while the shell is closed, through `CubeOverrides`.
5. **Deploy.** Staging the fairing (it carries `stagingEnabled`) or its action removes the shell: enclosure off, and
   the part flies its own cube. Panels as debris: out of scope; the shell just vanishes [H].
6. **Rendering:** out of scope; the shell is not drawn yet (follow-up).

## Verification

- Data: the census and the parse of the Ariane's profile.
- Sim tests:
  - a payload inside a closed fairing makes no drag or heat;
  - after deploy it does;
  - a part outside the profile is not enclosed;
  - the shell cube's frontal area is π r²;
  - a stack with a fairing has its centre of pressure behind its centre of mass in a sideslip, where without the
    shell it was ahead (state both).
- Live: `AscentToOrbitReport` on the stock `Ariane 5`. Record pitch through max Q, then outcome and orbit. Kerbal X is
  unchanged (it has no fairing).

## Outcome

- **Premise corrected.** In the stock `Ariane 5` the Poodle sits *below* the fairing (its origin y 19.57; fairing base
  y 21.28). The shell encloses the payload: the probe core, a small tank and 8 radial ore tanks, 10 parts.
- **Census.** 5 of 59 stock craft carry a fairing; heights 1.87–6.79 m, maximum radius 0.625–1.25 m, 3–8 sections;
  +Y is the shell axis in 5 of 5 (top node above, bottom below).
- **Built.**
  - `FairingShell` (data, parsed from the craft's `XSECTION`s) on `CraftAssemblyPart`.
  - `FairingAero`: enclosure by drag-cube box corners within r(h) + 0.1 m [H]; enclosed parts skipped in `Sample`
    (no drag, lift or body lift) and given exposure 0 for heating; a shell cube with top face π r_max² and coefficient
    0.1 + 0.9 (r_top/r_max)² [H], profile silhouette sides, the part's own bottom.
  - Deploy on staging or the part action ("Deploy fairing").
  - `DescribeAero` lists fairing state.
  - 24 tests. `dotnet test`: Data 722, Sim 1997. No moved tests.
- **Measured (sim, 5° sideslip, corpus Ariane).** The centre of lateral pressure moves from 2.04 m ahead of the CoM
  to 0.83 m ahead. Less unstable, but still ahead.
- **Live, `AscentToOrbitReport(80000, 80, 12)`:**

  | Time | Before | After |
  |---|---|---|
  | 41 s | 82.6° | 80.8° |
  | 51 s | 14.6° | 58.1° |
  | 61 s | −42° | 1.8° |

  The tumble came later, but it still came; the run crashed at 118 s, with max Q 87 kPa in the dive.
- **Not covered.**
  - Saves do not persist the shell, so a loaded game flies it bare.
  - `tools/Headless` does not apply shielding.
  - The shell is not drawn.
  - Flags on the shell are not enclosed.
