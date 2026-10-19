// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;
using Periapsis.Data.Physics;
using Periapsis.Sim.Curves;

namespace Periapsis.Sim.Aero;

/// <summary>
/// The seven <c>DRAG_*</c> curves of a <see cref="PhysicsConfig"/> as ready-to-evaluate
/// <see cref="HermiteCurve"/>s. Purely a cache — no physics lives here.
/// </summary>
internal sealed class DragCurves
{
    private static readonly ConditionalWeakTable<PhysicsConfig, DragCurves> Cache = new();

    private DragCurves(PhysicsConfig physics)
    {
        Tip = new HermiteCurve(physics.DragTip);
        Surface = new HermiteCurve(physics.DragSurface);
        Tail = new HermiteCurve(physics.DragTail);
        Multiplier = new HermiteCurve(physics.DragMultiplierCurve);
        Cd = new HermiteCurve(physics.DragCd);
        CdPower = new HermiteCurve(physics.DragCdPower);
        PseudoReynolds = new HermiteCurve(physics.DragPseudoReynolds);
    }

    public HermiteCurve Tip { get; }
    public HermiteCurve Surface { get; }
    public HermiteCurve Tail { get; }
    public HermiteCurve Multiplier { get; }
    public HermiteCurve Cd { get; }
    public HermiteCurve CdPower { get; }
    public HermiteCurve PseudoReynolds { get; }

    /// <summary>Curves for <paramref name="physics"/>, built once per config instance.</summary>
    public static DragCurves For(PhysicsConfig physics)
    {
        // Plan 391: GetValue, not TryGetValue then Add: parts are sampled on several threads, and two first calls must not both Add.
        return Cache.GetValue(physics, static p => new DragCurves(p));
    }
}

/// <summary>
/// One <see cref="LiftingSurfaceCurveSet"/>'s four curves as ready-to-evaluate
/// <see cref="HermiteCurve"/>s. Purely a cache — no physics lives here.
/// </summary>
internal sealed class LiftCurves
{
    private static readonly ConditionalWeakTable<LiftingSurfaceCurveSet, LiftCurves> Cache = new();

    private LiftCurves(LiftingSurfaceCurveSet set)
    {
        Lift = new HermiteCurve(set.Lift);
        LiftMach = new HermiteCurve(set.LiftMach);
        Drag = new HermiteCurve(set.Drag);
        DragMach = new HermiteCurve(set.DragMach);
    }

    public HermiteCurve Lift { get; }
    public HermiteCurve LiftMach { get; }
    public HermiteCurve Drag { get; }
    public HermiteCurve DragMach { get; }

    /// <summary>Curves for <paramref name="set"/>, built once per curve-set instance.</summary>
    public static LiftCurves For(LiftingSurfaceCurveSet set)
    {
        return Cache.GetValue(set, static s => new LiftCurves(s));
    }
}
