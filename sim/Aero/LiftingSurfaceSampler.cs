using Periapsis.Data.Physics;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Aero;

/// <summary>Result of one <see cref="LiftingSurfaceSampler"/> evaluation.</summary>
public readonly struct LiftSample
{
    public LiftSample(double lift, double inducedDrag, double liftCoefficient, double dragCoefficient, double dynamicPressure)
    {
        Lift = lift;
        InducedDrag = inducedDrag;
        LiftCoefficient = liftCoefficient;
        DragCoefficient = dragCoefficient;
        DynamicPressure = dynamicPressure;
    }

    /// <summary>
    /// Lift magnitude in newtons, signed by the sign of the angle of attack: positive means the force
    /// acts along the surface's lift direction (see <see cref="LiftingSurfaceSampler.LiftDirection"/>),
    /// negative means it acts against it.
    /// </summary>
    public double Lift { get; }

    /// <summary>Induced-drag magnitude in newtons, always ≥ 0, acting antiparallel to the airflow.</summary>
    public double InducedDrag { get; }

    /// <summary>The mach-corrected lift coefficient <c>Cl</c> before dynamic pressure and area.</summary>
    public double LiftCoefficient { get; }

    /// <summary>The mach-corrected drag coefficient <c>Cd</c> before dynamic pressure and area.</summary>
    public double DragCoefficient { get; }

    /// <summary>Dynamic pressure <c>½ρv²</c>, Pa.</summary>
    public double DynamicPressure { get; }
}

/// <summary>
/// Evaluates a lifting/control surface against an airflow — docs/09-simulation-core.md §1.5's abstract
/// <c>sample_lift(curve_set, aoa, mach, density, area) → {F_lift, F_induced_drag}</c>, using one of the
/// four <c>LIFTING_SURFACE_CURVES</c> sets from <c>Physics.cfg</c> (§1.4.3).
/// </summary>
/// <remarks>
/// <para>
/// Unlike <see cref="DragCubeSampler"/>, the composition here is <b>not</b> invented: the shipped
/// comments on the curve nodes state it almost completely, and this implementation follows them
/// literally. From the reference install's <c>Physics.cfg</c>, on the <c>lift</c> node: it "converts
/// Sin(AoA) into a lift coefficient (Cl) then multiplied by the below mach multiplier, dynamic
/// pressure, the wing area, and the global lift multiplier"; the <c>drag</c> node says the same with
/// "a drag coefficient (Cd)" and "the global lifting surface drag multiplier". So:
/// </para>
/// <code>
/// Cl    = lift(|sin α|) · liftMach(mach)
/// Cd    = drag(|sin α|) · dragMach(mach)
/// q     = ½ ρ v²
/// L     = sign(α) · Cl · q · area · liftMultiplier
/// D_ind =           Cd · q · area · liftDragMultiplier
/// </code>
/// <para>
/// Two details the comments do not settle, marked as such:
/// </para>
/// <list type="bullet">
///   <item><description><b>Sign handling <c>[H]</c>.</b> Both <c>lift</c> and <c>drag</c> curves are
///   authored over <c>sin α ∈ [0,1]</c> (the reference install's <c>Default</c> set runs 0 → 1). A
///   negative angle of attack is therefore evaluated at <c>|sin α|</c> and the sign carried onto the
///   lift only, drag staying positive — the standard symmetric-aerofoil assumption. Whether the
///   original treats a cambered surface asymmetrically is not something the curve data can
///   answer.</description></item>
///   <item><description><b><c>bodyLiftMultiplier</c> is not used here, deliberately.</b> Its own
///   shipped comment (docs/09 §1.4.1) is "multiplier to lift from non-lifting/control-surface parts",
///   i.e. it scales the body lift that a <i>drag cube</i> produces, not a lifting surface. This
///   sampler is the lifting-surface path, so it applies only <c>liftDragMultiplier</c> (to induced drag; plan 049 dropped <c>liftMultiplier</c> from lift, see <see cref="Sample"/>)
///   only. Where body lift enters the drag-cube path is not resolved by the data available to this
///   block — <see cref="DragCubeSampler"/> produces pure drag (a force antiparallel to the airflow)
///   and no body-lift component. That is a documented simplification of this block, not a claim that
///   stock body lift does not exist.</description></item>
/// </list>
/// <para>
/// As with <see cref="DragCubeSampler"/>, speed is passed explicitly alongside mach: dynamic pressure
/// needs <c>|v|</c> and mach alone cannot supply it without a local speed of sound this function does
/// not know.
/// </para>
/// </remarks>
public static class LiftingSurfaceSampler
{
    /// <summary>
    /// Evaluate the surface. <paramref name="angleOfAttack"/> is in <b>radians</b>, measured between
    /// the airflow and the surface's chord; its sign selects which way the lift acts.
    /// </summary>
    /// <param name="curveSet">One of <c>Physics.cfg</c>'s named <c>LIFTING_SURFACE</c> sets.</param>
    /// <param name="angleOfAttack">Angle of attack, radians (signed).</param>
    /// <param name="speed">Airspeed magnitude, m/s.</param>
    /// <param name="mach">Mach number.</param>
    /// <param name="density">Air density, kg/m³.</param>
    /// <param name="area">Reference (wing) area, m².</param>
    /// <param name="physics">Global scalars from <c>Physics.cfg</c>.</param>
    public static LiftSample Sample(
        LiftingSurfaceCurveSet curveSet,
        double angleOfAttack,
        double speed,
        double mach,
        double density,
        double area,
        PhysicsConfig physics)
    {
        Guard.ThrowIfNull(curveSet);
        Guard.ThrowIfNull(physics);
        if (speed < 0)
            throw new ArgumentOutOfRangeException(nameof(speed));
        if (density < 0)
            throw new ArgumentOutOfRangeException(nameof(density));
        if (mach < 0)
            throw new ArgumentOutOfRangeException(nameof(mach));
        if (area < 0)
            throw new ArgumentOutOfRangeException(nameof(area));

        if (speed == 0 || density == 0 || area == 0)
            return new LiftSample(0, 0, 0, 0, 0);

        var curves = LiftCurves.For(curveSet);
        var sinAoa = System.Math.Sin(angleOfAttack);
        var absSin = System.Math.Abs(sinAoa);

        var cl = curves.Lift.Evaluate(absSin) * curves.LiftMach.Evaluate(mach);
        var cd = curves.Drag.Evaluate(absSin) * curves.DragMach.Evaluate(mach);
        if (cd < 0)
            cd = 0;

        var q = 0.5 * density * speed * speed;
        var sign = sinAoa < 0 ? -1.0 : 1.0;

        // No liftMultiplier on lift (plan 049, [H]). Physics.cfg's comment says Cl is multiplied by
        // "the global lift multiplier" (0.036), but with it a stock fin makes ~1 % of a flat plate's
        // lift at the same q and AoA (105 N vs ~13 kN on the finned test rocket), and fins did
        // nothing measurable in flight. A public description of the game's lift gives
        // 0.5·ρ·V²·A·Cl with no multiplier, which lands at the flat-plate scale. Overturn with a
        // stock-UI lift readout for one surface at a stated speed and AoA.
        var lift = sign * cl * q * area;
        var inducedDrag = cd * q * area * physics.LiftDragMultiplier;

        return new LiftSample(lift, inducedDrag, cl, cd, q);
    }

    /// <summary>
    /// The unit direction a positive <see cref="LiftSample.Lift"/> acts along: perpendicular to the
    /// airflow, in the plane spanned by the airflow and the surface's chord-normal reference. Returns
    /// <see cref="Vec3.Zero"/> when the two inputs are parallel (no well-defined lift plane).
    /// </summary>
    /// <param name="velocityDirection">Velocity relative to the air; need not be unit.</param>
    /// <param name="surfaceNormal">The surface's reference normal; need not be unit.</param>
    public static Vec3 LiftDirection(Vec3 velocityDirection, Vec3 surfaceNormal)
    {
        var v = velocityDirection.Normalized;
        if (v.SqrMagnitude == 0)
            return Vec3.Zero;

        // Component of the surface normal orthogonal to the airflow (Gram-Schmidt).
        var n = surfaceNormal - v * Vec3.Dot(surfaceNormal, v);
        return n.SqrMagnitude == 0 ? Vec3.Zero : n.Normalized;
    }

    /// <summary>
    /// Convenience: the full force vector of a surface — lift along
    /// <see cref="LiftDirection(Vec3, Vec3)"/> plus induced drag antiparallel to the airflow.
    /// </summary>
    public static Vec3 Force(
        LiftSample sample,
        Vec3 velocityDirection,
        Vec3 surfaceNormal)
    {
        var v = velocityDirection.Normalized;
        var liftDir = LiftDirection(velocityDirection, surfaceNormal);
        return liftDir * sample.Lift + v * -sample.InducedDrag;
    }
}
