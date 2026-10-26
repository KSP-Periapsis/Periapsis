# Plan 655: a part snapped to a meridian of a cylinder faces straight outward

**Status:** done, not merged (owner tests first; owner pre-approved the plan stage, 2026-10-26)

## Problem
Owner (2026-10-26): placing parts around a cylinder is not facing directly outward in the 1/8 steps. With the angle snap on, a part's position goes to one of the eight meridians (45 degrees) but its attach axis stayed the mesh's FACET normal there, not the cylinder's radial direction: on a 12-sided tank that is up to 15 degrees off, and the part leaned.

**Diagnosis (measured through the real hover and click path, symmetry x1):** a thermometer on a tank, snap on, hovered between meridians: at the odd meridians (45, 135 degrees from the tank's X) its attach axis was 14.987 degrees off the outward radial direction; at the even ones 0.000 (the facets face them). `EditorSurfaceAttach.Resolve` snaps the point, re-probes the mesh under it (plan 557) and takes that facet's normal; `SquareNormalToAxis` then leaves any heading error above 12 degrees alone (so that flat faces keep theirs).

## Fix
`EditorSurfaceAttach.Resolve`, in the snap branch (already limited to a round hull by `IsOnRoundHull`): after the re-probe the normal is squared to the radial direction with no angle limit (`SquareNormalToAxis(..., maxDegrees: 180)`), keeping its slope along the axis (a cone still lies against its slope). Without the snap nothing changes (the 12 degree squaring is as before). Mirror and Radial symmetry are untouched (the owner: "mirroring works as per the earlier task").

## Checks
- `SnapNormal655Tests`: a faceted hull (the mesh answers 15 degrees off) with the hit at five azimuths and a rotated parent: the snapped normal equals the radial direction to 1e-9 and the point is on the meridian; a cone keeps its slope along the axis.
- `-harness editor-fixes -sym638 snap` (symmetry x1, snap on, real cursor ray and click): a thermometer on a standing tank in the assembly building and on a tank lying in the spaceplane hangar, hovered at five points between meridians: it sits on a meridian (within 0.5 degrees) and its attach axis is within 0.5 degrees of the outward radial direction. Before the fix 14.987 degrees at the odd meridians (the run fails); after, 0.000 at all ten. Pictures `editor-655-snap-*.png`.
- `-sym638 nudge` ran its assembly-building half in the spaceplane hangar (the open editor was handed back); it now closes the editor first. Harness only.

## Outcome
All pass (numbers above). Not done: with the snap OFF a facet's normal more than 12 degrees off the radial direction is still taken as the mesh says (the 12 degree squaring is unchanged; a hover at a free point on a 12-sided tank can lean by up to its facet error, 15 degrees).
