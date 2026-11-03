# 1424: a broken leg keeps its broken look after a load

**Status:** done. **Owner report (2026-11-02):** after loading a save, a broken landing leg behaves broken but is drawn whole.

## Diagnosis
The state is saved and restored (plan 430, `PERIAPSIS_BROKEN_PARTS`; `PartBreakage430Tests` now also checks that the render snapshot of a loaded world carries the same `Broken` flags). The fault is in the draw order in `VesselNodes.PosePart`:
`PartPoseNodes.ApplyBroken` bent the strut first, then `DeployNodes.Apply` wrote the deploy clip's pose onto the same strut node. Live, the deploy fraction does not change after the break, so the bend survives. After a load the part nodes are built fresh, the deploy clip writes its first pose after the bend, and `ApplyBroken` never runs again (it acts only on a change of the flag): the leg is drawn straight.

## Change
- `PosePart` applies the broken look after the deploy pose, and passes `forceReapply` when the deploy pose just wrote (first frame, or a deploy change on a broken leg).
- `PartPoseNodes.ApplyBroken(broken, forceReapply)`.
- Harness: `-harness science -science-script kits` first breaks two gear parts, records the drawn subtree (transforms and visibility), frees the drawn nodes (what a load does), and compares (`ScienceCheck.Kits.cs`). On the buggy build with `-craft "<install>/Ships/VAB/Two-Stage Lander.craft"` it fails; with the fix it passes. (On the default Aeris 4A the gear bay's strut is not touched by the deploy clip, so it passes either way.)

## Outcome
Quick tier and `PartBreakage430Tests` pass; Godot builds with 0 warnings. Wheels (damaged/undamaged transform) and panels (hidden) are state-driven and were not affected.
