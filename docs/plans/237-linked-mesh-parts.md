# 237-linked-mesh-parts.md — Fuel lines and struts reach their target

**Status:** DONE (2026-10-14). Fuel lines and struts carry `PARTDATA` pos/rot/dir and are drawn from their mount to their target, in flight and in the editor.
**Branch:** `237-linked-mesh-parts`
**Fixes:** known-bugs "Craft loading: fuel lines stick out" (entry removed).

## Goal

A fuel line or strut loaded from a craft is drawn from its mount to the point it was attached to: the line runs
between the two caps and does not stick out, in flight and in the vessel editor.

## Problem

Fuel lines (`fuelLine`) and struts (`strutConnector`) are compound parts: the craft's `partName` reads `CompoundPart`, and
they carry `CModuleLinkedMesh` (`lineObjName = obj_line`, `targetAnchorName = obj_targetAnchor`, `anchorCapName =
obj_anchorCap`, `targetCapName = obj_targetCap`). Each saved instance has
`PARTDATA { tgt, pos, rot, dir }`. In the stock `Aeris 4A`, for example, a line has pos (−0.224, −0.054, 0.081), rot
(0, 0.5, 0, 0.866) and dir (−0.917, −0.222, 0.331).

We read only `tgt` (`docs/01` §12.6.5, for fuel flow). The renderer draws the model in its rest pose, so the two
`Aeris 4A` lines stand up from the fuselage as a yellow X (owner, 2026-10-14).

## Solution

1. **Data.** Read `PARTDATA` `pos` (vector), `rot` (quaternion xyzw) and `dir` (vector) for any part whose definition
   has `CModuleLinkedMesh`. Carry them on the craft part and the assembly part beside `tgt` (find where `tgt` is
   carried: `CraftPart`, `CraftAssembly`, the editor loader and writer). The writer emits them back so a round trip
   keeps them. `[C]` keys, as in the craft text; `[P]` frame: the line part's own local frame, the frame its model is
   built in. Check that frame with the live capture.
2. **Render** (`PartVesselRenderer` and the editor preview, through the part-model setup they share):
   - `obj_targetAnchor` (and `obj_targetCap`, if it is not already its child) is placed at `pos` with rotation `rot`, in
     the part model's local frame.
   - `obj_line` is aimed from the anchor cap toward the target anchor and stretched along its long axis so its far end
     meets the target. Read the line's rest length and axis from its mesh bounds once.
   - With no `PARTDATA` (a line placed in our editor and not yet linked), leave the rest pose.
   - Label `[H]`: the stretch rule, chosen to make the line meet both caps.
3. **Docs.** `docs/01` §12.6.5 gets the `pos`/`rot`/`dir` keys and their measured presence, and the render rule
   (`[H]`).
4. **Harness.** `DescribeLinkedParts(vesselIndex = 0)` lists each compound part: target id, pos, line world length,
   and the gap between the line's far end and the target anchor (should be about 0).

## Verification

| Case | Expected |
|---|---|
| Unit: craft text with a fuel line `PARTDATA` → pos/rot/dir carried; written back identically | |
| Live: `Aeris 4A` on the runway, top and side captures | lines lie along the fuselage between tanks; no yellow X |
| Live: `DescribeLinkedParts` | gap about 0 for every line |
| Live: a stock craft with struts (e.g. one listed by a corpus grep for `strutConnector`) | struts span their two parts |
| `dotnet test`, Unity console | green, 0 errors |

## Outcome

Implemented by Sonnet, reviewed. `dotnet test`: Data 811, Sim 2371 (4 new). Census: 137 of 137 linked parts across the 59
stock craft carry pos/rot/dir, and `dir` is `pos` normalised. Live (2026-10-14):
- `Aeris 4A`: `DescribeLinkedParts` lists 2 fuel lines, |pos| 0.244 m, gap 0.0000 m. Top and front captures show short ducts
  between the nacelle tanks and the fuselage, and the yellow X is gone.
- `Crater Crawler`: 6 struts (0.16–2.0 m), gap 0.0000 m, nothing sticking out.
- Unity console: 0 errors.

Not checked: the editor preview visually.
