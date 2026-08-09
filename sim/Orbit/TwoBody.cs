using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Textbook two-body conversions and on-rails elliptical propagation (docs/09 §2.2).
/// Ellipses only: <c>0 ≤ e &lt; 1 − ε</c>. Synthetic μ only in callers/tests.
/// </summary>
public static class TwoBody
{
    /// <summary>Mean motion for an ellipse: <c>n = √(μ / a³)</c>.</summary>
    public static double MeanMotion(double mu, double semiMajorAxis)
    {
        if (semiMajorAxis <= 0)
            throw new ArgumentOutOfRangeException(nameof(semiMajorAxis), "Elliptical SMA must be positive.");
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "Gravitational parameter must be positive.");
        return System.Math.Sqrt(mu / (semiMajorAxis * semiMajorAxis * semiMajorAxis));
    }

    /// <summary>Orbital period <c>T = 2π √(a³/μ)</c> for an ellipse.</summary>
    public static double Period(double mu, double semiMajorAxis) =>
        OrbitalMath.TwoPi / MeanMotion(mu, semiMajorAxis);

    /// <summary>Periapsis radius <c>a(1−e)</c>.</summary>
    public static double PeriapsisRadius(double semiMajorAxis, double eccentricity) =>
        semiMajorAxis * (1.0 - eccentricity);

    /// <summary>Apoapsis radius <c>a(1+e)</c>.</summary>
    public static double ApoapsisRadius(double semiMajorAxis, double eccentricity) =>
        semiMajorAxis * (1.0 + eccentricity);

    /// <summary>
    /// Classical elements from inertial state at time <paramref name="epoch"/>.
    /// Near-circular: freezes ω = 0. Near-equatorial: freezes Ω = 0 (docs/09 §2.2).
    /// </summary>
    public static OrbitalElements ElementsFromState(
        double mu,
        StateVector state,
        double epoch = 0,
        int bodyRefId = 0)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu));

        var r = state.Position;
        var v = state.Velocity;
        var rMag = r.Magnitude;
        var vMag = v.Magnitude;
        if (rMag == 0)
            throw new ArgumentException("Position magnitude must be non-zero.", nameof(state));

        var h = Vec3.Cross(r, v);
        var hMag = h.Magnitude;
        if (hMag == 0)
            throw new ArgumentException("Angular momentum is zero (radial trajectory).", nameof(state));

        // Node vector: k × h
        var n = new Vec3(-h.Y, h.X, 0);
        var nMag = n.Magnitude;

        // Eccentricity vector
        var v2 = vMag * vMag;
        var rv = Vec3.Dot(r, v);
        var eVec = ((v2 - mu / rMag) * r - rv * v) / mu;
        var e = eVec.Magnitude;

        // Specific energy → semi-major axis
        var energy = v2 * 0.5 - mu / rMag;
        if (energy >= 0)
            throw new ArgumentException("State is not bound (energy ≥ 0); elliptical conversion only.", nameof(state));
        var a = -mu / (2.0 * energy);

        if (e >= 1.0 - OrbitalMath.DegenerateEpsilon)
            throw new ArgumentException("Eccentricity not strictly elliptical.", nameof(state));

        // Inclination
        var i = OrbitalMath.ClampAcos(h.Z / hMag);

        // LAN (Ω)
        double omegaLan;
        if (nMag < OrbitalMath.DegenerateEpsilon || i < OrbitalMath.DegenerateEpsilon)
        {
            // Near-equatorial: freeze Ω = 0
            omegaLan = 0;
        }
        else
        {
            omegaLan = OrbitalMath.ClampAcos(n.X / nMag);
            if (n.Y < 0)
                omegaLan = OrbitalMath.TwoPi - omegaLan;
        }

        // Argument of periapsis (ω)
        double aop;
        if (e < OrbitalMath.DegenerateEpsilon)
        {
            // Near-circular: freeze ω = 0; true anomaly measured from node or from +x
            aop = 0;
        }
        else if (nMag < OrbitalMath.DegenerateEpsilon || i < OrbitalMath.DegenerateEpsilon)
        {
            // Equatorial: ω from eccentricity vector in equatorial plane
            aop = System.Math.Atan2(eVec.Y, eVec.X);
            if (h.Z < 0)
                aop = OrbitalMath.TwoPi - aop;
            aop = OrbitalMath.WrapTwoPi(aop);
        }
        else
        {
            aop = OrbitalMath.ClampAcos(Vec3.Dot(n, eVec) / (nMag * e));
            if (eVec.Z < 0)
                aop = OrbitalMath.TwoPi - aop;
        }

        // True anomaly
        double nu;
        if (e < OrbitalMath.DegenerateEpsilon)
        {
            if (nMag < OrbitalMath.DegenerateEpsilon || i < OrbitalMath.DegenerateEpsilon)
            {
                // Circular equatorial: angle from +X in orbital plane
                nu = System.Math.Atan2(r.Y, r.X);
                if (h.Z < 0)
                    nu = OrbitalMath.TwoPi - nu;
            }
            else
            {
                nu = OrbitalMath.ClampAcos(Vec3.Dot(n, r) / (nMag * rMag));
                if (r.Z < 0)
                    nu = OrbitalMath.TwoPi - nu;
            }
        }
        else
        {
            nu = OrbitalMath.ClampAcos(Vec3.Dot(eVec, r) / (e * rMag));
            if (rv < 0)
                nu = OrbitalMath.TwoPi - nu;
        }

        nu = OrbitalMath.WrapTwoPi(nu);

        // Eccentric anomaly from true anomaly, then mean anomaly
        var cosNu = System.Math.Cos(nu);
        var sinNu = System.Math.Sin(nu);
        var cosE = (e + cosNu) / (1.0 + e * cosNu);
        var sinE = (System.Math.Sqrt(1.0 - e * e) * sinNu) / (1.0 + e * cosNu);
        var E = System.Math.Atan2(sinE, cosE);
        var M = OrbitalMath.WrapTwoPi(E - e * System.Math.Sin(E));

        return new OrbitalElements(
            a,
            e,
            i,
            OrbitalMath.WrapTwoPi(aop),
            OrbitalMath.WrapTwoPi(omegaLan),
            M,
            epoch,
            bodyRefId);
    }

    /// <summary>
    /// Inertial state from classical elements at absolute time <paramref name="time"/>.
    /// Propagates mean anomaly from epoch with elliptical Kepler equation.
    /// </summary>
    public static StateVector StateFromElements(double mu, OrbitalElements elements, double time)
    {
        ValidateEllipse(mu, elements);

        var n = MeanMotion(mu, elements.SemiMajorAxis);
        var M = OrbitalMath.WrapTwoPi(elements.MeanAnomaly + n * (time - elements.Epoch));
        var E = SolveKeplerElliptical(M, elements.Eccentricity);
        return StateFromAnomaly(mu, elements, E);
    }

    /// <summary>State at the elements' epoch (no propagation).</summary>
    public static StateVector StateAtEpoch(double mu, OrbitalElements elements) =>
        StateFromElements(mu, elements, elements.Epoch);

    /// <summary>On-rails: elements at epoch → state at <paramref name="time"/>.</summary>
    public static StateVector PropagateOnRails(double mu, OrbitalElements elements, double time) =>
        StateFromElements(mu, elements, time);

    private static void ValidateEllipse(double mu, OrbitalElements elements)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu));
        if (elements.SemiMajorAxis <= 0)
            throw new ArgumentOutOfRangeException(nameof(elements), "Elliptical SMA must be positive.");
        if (elements.Eccentricity < 0 || elements.Eccentricity >= 1.0 - OrbitalMath.DegenerateEpsilon)
            throw new ArgumentOutOfRangeException(nameof(elements), "Eccentricity must satisfy 0 ≤ e < 1−ε.");
    }

    /// <summary>Newton-Raphson solution of M = E − e sin E.</summary>
    public static double SolveKeplerElliptical(double meanAnomaly, double eccentricity, int maxIterations = 50)
    {
        meanAnomaly = OrbitalMath.WrapTwoPi(meanAnomaly);
        // Initial guess (good for e < ~0.8)
        var E = eccentricity < 0.8
            ? meanAnomaly
            : System.Math.PI;

        for (var i = 0; i < maxIterations; i++)
        {
            var f = E - eccentricity * System.Math.Sin(E) - meanAnomaly;
            var fp = 1.0 - eccentricity * System.Math.Cos(E);
            var dE = f / fp;
            E -= dE;
            if (System.Math.Abs(dE) < 1e-14)
                break;
        }

        return E;
    }

    private static StateVector StateFromAnomaly(double mu, OrbitalElements el, double E)
    {
        var a = el.SemiMajorAxis;
        var e = el.Eccentricity;
        var cosE = System.Math.Cos(E);
        var sinE = System.Math.Sin(E);
        var sqrtOneMe2 = System.Math.Sqrt(1.0 - e * e);

        // Perifocal position
        var xP = a * (cosE - e);
        var yP = a * sqrtOneMe2 * sinE;
        var rP = new Vec3(xP, yP, 0);

        // Perifocal velocity
        var n = MeanMotion(mu, a);
        var factor = (a * a * n) / rP.Magnitude;
        var vP = new Vec3(-factor * sinE, factor * sqrtOneMe2 * cosE, 0);

        // Rotate perifocal → inertial (3-1-3: Ω, i, ω)
        var r = RotatePerifocalToInertial(rP, el.LongitudeOfAscendingNode, el.Inclination, el.ArgumentOfPeriapsis);
        var v = RotatePerifocalToInertial(vP, el.LongitudeOfAscendingNode, el.Inclination, el.ArgumentOfPeriapsis);
        return new StateVector(r, v);
    }

    private static Vec3 RotatePerifocalToInertial(Vec3 p, double lan, double inc, double aop)
    {
        var cosO = System.Math.Cos(lan);
        var sinO = System.Math.Sin(lan);
        var cosI = System.Math.Cos(inc);
        var sinI = System.Math.Sin(inc);
        var cosW = System.Math.Cos(aop);
        var sinW = System.Math.Sin(aop);

        // PQW → IJK rotation matrix columns (standard)
        var r11 = cosO * cosW - sinO * sinW * cosI;
        var r12 = -cosO * sinW - sinO * cosW * cosI;
        var r13 = sinO * sinI;
        var r21 = sinO * cosW + cosO * sinW * cosI;
        var r22 = -sinO * sinW + cosO * cosW * cosI;
        var r23 = -cosO * sinI;
        var r31 = sinW * sinI;
        var r32 = cosW * sinI;
        var r33 = cosI;

        return new Vec3(
            r11 * p.X + r12 * p.Y + r13 * p.Z,
            r21 * p.X + r22 * p.Y + r23 * p.Z,
            r31 * p.X + r32 * p.Y + r33 * p.Z);
    }
}
