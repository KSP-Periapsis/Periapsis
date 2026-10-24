# 595 - Solid boosters on a radial decoupler

Owner report 2026-10-24: a Kickback or Pollux did not sit on a radial decoupler (it went into the tank), the Thumper did; and with 2x Mirror in the VAB the twin of a Thumper on a decoupler stood nozzle up and higher.

## Diagnosis

1. **Booster sinks into the tank.** The three boosters have the same `node_attach` shape as the Thumper (node on the -Z side, direction +Z, same attach rules), so the surface rule is not the difference. Their stack nodes are: a Kickback's lie 7.4 m, a Pollux's 7.8 m from the origin. With one in hand a free node of the tank came within the 90 px screen snap (`SnapScreenPixels`) of one of the booster's own nodes, and the stack snap won over the decoupler under the cursor. Plan 528's radial-first rule (a surface mount beats a stack snap farther than 0.25 m) only covered parts whose stack nodes lie on the surface node, so it did not apply. Fix: `EditorPlacement.IsSolidBooster` (an engine module with a `SolidFuel` propellant); `IsRadialFirst` is true for those.
2. **Twin upside down.** A part on a radial decoupler pair is carried to the twin decoupler by `EditorSymmetryCopies.CarryToSibling` -> `EditorSymmetry.ReflectAcrossPair`. That reflection took "forward" (the axis the part keeps) as the horizontal line along the mirror plane. In the VAB the vessel stands up, so a booster's own X lay along that "forward" and plan 561's rule moved the negated axis off it onto Y: the twin was turned end for end (and the height number the harness read was the primary's). The decoupler twin itself (`OppositeTwin`) was right (up axis +1.00 for both). `ReflectAcrossPair` has a new `vesselStandsUp` argument (true in the VAB); the forward axis is then the vertical.

## Tests

`BoosterOnRadialDecoupler595Tests`: twin of a booster on the decoupler pair keeps its up axis and height (fails with up -1.00 before the change for Thumper, Kickback, S2-33 and RT-10), a sweep of every surface-mountable part on the pair keeps its vertical when upright, and the boosters are radial first (tank and liquid engine are not).

## Outcome

- `dotnet test` filtered to BoosterOnRadialDecoupler595, SurfaceAttach528, Symmetry and Mirror: 110 passed.
- `-harness editor-fixes` fails the same lines before and after (basicFin, structuralWing, radialDecoupler, roverWheel1, GearSmall, landingLeg1 Mirror/Radial height lines and two `children` lines). They are the SPH checks written for plan 558's Mirror (twin at the same height) and now contradict plan 560's opposite-side Mirror (twin at the negated girth offset); this change does not touch the SPH path. Not fixed here: the check expectations need the owner's decision.
- Not checked in a live VAB harness run (no VAB placement scenario exists); the stack-snap diagnosis is from the rule and the node distances, so the owner should confirm a Kickback and a Pollux on a TT-38K.
