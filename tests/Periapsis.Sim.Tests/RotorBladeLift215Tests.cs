// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Curves;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 215: a surface naming an unknown set samples its inline curve; a missing curve comes from Default.</summary>
public sealed class RotorBladeLift215Tests
{
    private const string Cfg = """
        dragMultiplier = 1
        dragCubeMultiplier = 1
        angularDragMultiplier = 1
        liftMultiplier = 1
        liftDragMultiplier = 1
        bodyLiftMultiplier = 1
        partRBMassMin = 1
        DRAG_TIP { }
        DRAG_SURFACE { }
        DRAG_TAIL { }
        DRAG_MULTIPLIER { }
        DRAG_CD { }
        DRAG_CD_POWER { }
        DRAG_PSEUDOREYNOLDS { }
        LIFTING_SURFACE_CURVES
        {
            LIFTING_SURFACE
            {
                name = Default
                lift { key = 0 0 1 1
                       key = 1 1 1 1 }
                liftMach { key = 0 1 0 0 }
                drag { key = 0 0.1 0 0 }
                dragMach { key = 0 1 0 0 }
            }
        }
        """;

    [Fact]
    public void Inline_lift_curve_scales_lift_and_the_other_curves_come_from_Default()
    {
        var physics = PhysicsConfig.Parse(Cfg);
        var inline = new[] { Keyframe.Explicit(0, 0, 3, 3), Keyframe.Explicit(1, 3, 3, 3) };
        var entry = new LiftingSurfaceEntry("blade", 100, "Custom", InlineCurves: new InlineLiftCurves(inline, null, null, null));
        var set = physics.ResolveSurfaceCurveSet(entry)!;
        var def = physics.LiftingSurfaceCurves["Default"];

        var custom = LiftingSurfaceSampler.Sample(set, 0.2, 100, 0.3, 1.0, 100, physics);
        var dflt = LiftingSurfaceSampler.Sample(def, 0.2, 100, 0.3, 1.0, 100, physics);
        Assert.True(custom.Lift > 0);
        Assert.InRange(custom.LiftCoefficient / dflt.LiftCoefficient, 2.9, 3.1);
        // Drag curve is Default's: the curve drag coefficient matches.
        Assert.InRange(custom.DragCoefficient, dflt.DragCoefficient * 0.99, dflt.DragCoefficient * 1.01 + 1e-9);
    }
}
