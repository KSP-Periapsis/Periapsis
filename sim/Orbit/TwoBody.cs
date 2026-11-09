// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Textbook two-body conversions and on-rails propagation (docs/09 §2.2).
/// Supports ellipses (<c>0 ≤ e &lt; 1−ε</c>, <c>a &gt; 0</c>) and hyperbolas
/// (<c>e &gt; 1+ε</c>, <c>a &lt; 0</c>). Parabolic edge cases are rejected.
/// Synthetic μ only in callers/tests.
/// </summary>
public static class TwoBody
{
    /// <summary>
    /// Mean motion magnitude <c>n = √(μ / |a|³)</c> (ellipse or hyperbola).
    /// </summary>
    public static double MeanMotion(double mu, double semiMajorAxis)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu), "Gravitational parameter must be positive.");
        if (semiMajorAxis == 0)
            throw new ArgumentOutOfRangeException(nameof(semiMajorAxis), "Semi-major axis must be non-zero.");
        var absA = System.Math.Abs(semiMajorAxis);
        return System.Math.Sqrt(mu / (absA * absA * absA));
    }

    /// <summary>Orbital period <c>T = 2π √(a³/μ)</c> for an ellipse only.</summary>
    public static double Period(double mu, double semiMajorAxis)
    {
        if (semiMajorAxis <= 0)
            throw new ArgumentOutOfRangeException(nameof(semiMajorAxis), "Period is defined for ellipses only (a > 0).");
        return OrbitalMath.TwoPi / MeanMotion(mu, semiMajorAxis);
    }

    /// <summary>Periapsis radius <c>a(1−e)</c> (works for signed <c>a</c> on hyperbolas).</summary>
    public static double PeriapsisRadius(double semiMajorAxis, double eccentricity) =>
        semiMajorAxis * (1.0 - eccentricity);

    /// <summary>Apoapsis radius <c>a(1+e)</c> (ellipses only; meaningless for <c>e ≥ 1</c>).</summary>
    public static double ApoapsisRadius(double semiMajorAxis, double eccentricity) =>
        semiMajorAxis * (1.0 + eccentricity);

    /// <summary>
    /// Hyperbolic excess speed <c>v∞ = √(−μ/a)</c> for <c>a &lt; 0</c> (docs/09 §2.2).
    /// </summary>
    public static double ExcessSpeed(double mu, double semiMajorAxis)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu));
        if (semiMajorAxis >= 0)
            throw new ArgumentOutOfRangeException(nameof(semiMajorAxis), "v∞ requires hyperbolic a < 0.");
        return System.Math.Sqrt(-mu / semiMajorAxis);
    }

    /// <summary>Specific orbital energy from elements: <c>ε = −μ/(2a)</c>.</summary>
    public static double SpecificEnergy(double mu, double semiMajorAxis)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu));
        if (semiMajorAxis == 0)
            throw new ArgumentOutOfRangeException(nameof(semiMajorAxis));
        return -mu / (2.0 * semiMajorAxis);
    }

    /// <summary>
    /// Classical elements from inertial state at time <paramref name="epoch"/>.
    /// Near-circular: freezes ω = 0. Near-equatorial: freezes Ω = 0 (docs/09 §2.2).
    /// Bound → ellipse; unbound (ε &gt; 0) → hyperbola with <c>a &lt; 0</c>.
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

        var n = new Vec3(-h.Y, h.X, 0);
        var nMag = n.Magnitude;

        var v2 = vMag * vMag;
        var rv = Vec3.Dot(r, v);
        var eVec = ((v2 - mu / rMag) * r - rv * v) / mu;
        var e = eVec.Magnitude;

        var energy = v2 * 0.5 - mu / rMag;
        // Near-parabolic (|e − 1| ≤ ε, or an energy at rounding level): stored as the representative conic e = 1 + ε/2 with a = p / (1 − e²), so the
        // semi-latus rectum p = h²/μ is exact; the mean anomaly is n·τ with τ the Barker time since periapsis (see StateFromElements).
        // A bound or unbound radial orbit (h ≈ 0) also has e ≈ 1, with an energy far from zero: that is not near-parabolic and keeps its old handling.
        var relativeEnergy = System.Math.Abs(energy) / System.Math.Abs(mu / rMag);
        var nearParabolic = (System.Math.Abs(e - 1.0) <= OrbitalMath.DegenerateEpsilon && relativeEnergy < 1e-8)
            || relativeEnergy < 1e-14;
        var eStored = e;
        double a;
        bool isEllipse;
        if (nearParabolic)
        {
            isEllipse = false;
            eStored = NearParabolicEccentricity;
            a = hMag * hMag / mu / ((1.0 - eStored) * (1.0 + eStored));
            e = 1.0;
        }
        else
        {
            a = -mu / (2.0 * energy);
            isEllipse = energy < 0;
        }
        var isHyperbola = !isEllipse;

        if (!nearParabolic && isEllipse && e >= 1.0 - OrbitalMath.DegenerateEpsilon)
            throw new ArgumentException("Bound state with e ≥ 1−ε is inconsistent.", nameof(state));
        if (!nearParabolic && isHyperbola && e <= 1.0 + OrbitalMath.DegenerateEpsilon)
            throw new ArgumentException("Unbound state with e ≤ 1+ε is inconsistent.", nameof(state));

        var i = OrbitalMath.ClampAcos(h.Z / hMag);

        double omegaLan;
        if (nMag < OrbitalMath.DegenerateEpsilon || i < OrbitalMath.DegenerateEpsilon)
            omegaLan = 0;
        else
        {
            omegaLan = OrbitalMath.ClampAcos(n.X / nMag);
            if (n.Y < 0)
                omegaLan = OrbitalMath.TwoPi - omegaLan;
        }

        double aop;
        if (isEllipse && e < OrbitalMath.DegenerateEpsilon)
            aop = 0;
        else if (nMag < OrbitalMath.DegenerateEpsilon || i < OrbitalMath.DegenerateEpsilon)
        {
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

        double nu;
        if (isEllipse && e < OrbitalMath.DegenerateEpsilon)
        {
            if (nMag < OrbitalMath.DegenerateEpsilon || i < OrbitalMath.DegenerateEpsilon)
            {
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

            nu = OrbitalMath.WrapTwoPi(nu);
        }
        else
        {
            // Signed true anomaly via atan2 for correct hyperbola approach/depart branches.
            var cosNu = System.Math.Clamp(Vec3.Dot(eVec, r) / (e * rMag), -1.0, 1.0);
            // sin(ν) = ±|r×e| sign from h · (e × r)
            var eCrossR = Vec3.Cross(eVec, r);
            var sinNu = System.Math.Clamp(Vec3.Dot(h, eCrossR) / (hMag * e * rMag), -1.0, 1.0);
            nu = System.Math.Atan2(sinNu, cosNu);
            if (isEllipse)
                nu = OrbitalMath.WrapTwoPi(nu);
        }

        double M;
        if (nearParabolic)
        {
            // Barker: τ = ½·√(p³/μ)·(D + D³/3), D = tan(ν/2); M = n·τ with the stored a.
            var p = hMag * hMag / mu;
            var d = System.Math.Tan(nu * 0.5);
            var tau = 0.5 * System.Math.Sqrt(p * p * p / mu) * (d + d * d * d / 3.0);
            M = MeanMotion(mu, a) * tau;
        }
        else if (isEllipse)
        {
            var cosNu = System.Math.Cos(nu);
            var sinNu = System.Math.Sin(nu);
            var cosE = (e + cosNu) / (1.0 + e * cosNu);
            var sinE = (System.Math.Sqrt(1.0 - e * e) * sinNu) / (1.0 + e * cosNu);
            var E = System.Math.Atan2(sinE, cosE);
            M = OrbitalMath.WrapTwoPi(E - e * System.Math.Sin(E));
        }
        else
        {
            // Hyperbolic anomaly from true anomaly
            var cosNu = System.Math.Cos(nu);
            var sinNu = System.Math.Sin(nu);
            var coshF = (e + cosNu) / (1.0 + e * cosNu);
            var sinhF = (System.Math.Sqrt(e * e - 1.0) * sinNu) / (1.0 + e * cosNu);
            var F = Asinh(sinhF);
            // Prefer acosh sign when cosh is more stable
            if (coshF >= 1.0)
            {
                var FFromCosh = System.Math.Sign(sinhF) * Acosh(coshF);
                if (System.Math.Abs(sinhF) < 1e-8)
                    F = FFromCosh;
                else
                    F = 0.5 * (F + FFromCosh);
            }

            M = e * System.Math.Sinh(F) - F;
        }

        return new OrbitalElements(
            a,
            eStored,
            i,
            OrbitalMath.WrapTwoPi(aop),
            OrbitalMath.WrapTwoPi(omegaLan),
            M,
            epoch,
            bodyRefId);
    }

    /// <summary>
    /// Inertial state from classical elements at absolute time <paramref name="time"/>.
    /// Ellipse: Kepler <c>M = E − e sin E</c>. Hyperbola: <c>M = e sinh F − F</c>.
    /// </summary>
    public static StateVector StateFromElements(double mu, OrbitalElements elements, double time)
    {
        ValidateConic(mu, elements);

        var n = MeanMotion(mu, elements.SemiMajorAxis);
        var dt = time - elements.Epoch;

        if (IsNearParabolic(elements))
            return StateFromParabolic(mu, elements, elements.MeanAnomaly / n + dt);

        if (elements.Eccentricity < 1.0)
        {
            var M = OrbitalMath.WrapTwoPi(elements.MeanAnomaly + n * dt);
            var E = SolveKeplerElliptical(M, elements.Eccentricity);
            return StateFromEllipticAnomaly(mu, elements, E);
        }

        var Mh = elements.MeanAnomaly + n * dt;
        var F = SolveKeplerHyperbolic(Mh, elements.Eccentricity);
        return StateFromHyperbolicAnomaly(mu, elements, F);
    }

    /// <summary>
    /// Inertial state at a given true anomaly (ellipse only). Used to sample
    /// orbit polylines uniformly in angle so a 128-gon does not cut chords
    /// several body-radii inside the real ellipse.
    /// </summary>
    public static StateVector StateFromTrueAnomaly(
        double mu, OrbitalElements elements, double trueAnomalyRadians)
    {
        ValidateConic(mu, elements);
        if (elements.Eccentricity >= 1.0 - OrbitalMath.DegenerateEpsilon)
            throw new ArgumentException("StateFromTrueAnomaly requires a bound ellipse.", nameof(elements));

        var e = elements.Eccentricity;
        var c = System.Math.Cos(trueAnomalyRadians);
        var s = System.Math.Sin(trueAnomalyRadians);
        var denom = 1.0 + e * c;
        if (System.Math.Abs(denom) < 1e-15)
            denom = 1e-15;
        var cosE = (e + c) / denom;
        var sinE = System.Math.Sqrt(System.Math.Max(0.0, 1.0 - e * e)) * s / denom;
        var E = System.Math.Atan2(sinE, cosE);
        return StateFromEllipticAnomaly(mu, elements, E);
    }

    /// <summary>State at the elements' epoch (no propagation).</summary>
    public static StateVector StateAtEpoch(double mu, OrbitalElements elements) =>
        StateFromElements(mu, elements, elements.Epoch);

    /// <summary>On-rails: elements at epoch → state at <paramref name="time"/>.</summary>
    public static StateVector PropagateOnRails(double mu, OrbitalElements elements, double time) =>
        StateFromElements(mu, elements, time);

    /// <summary>
    /// Re-derive elements about a new attractor without changing the inertial state vector
    /// (SOI handoff: continuous r,v; new μ / body id — docs/09 §2.3).
    /// <paramref name="stateRelativeToNewBody"/> is position/velocity relative to the new body centre
    /// in the shared inertial frame.
    /// </summary>
    public static OrbitalElements ReelementiseAbout(
        double muNew,
        StateVector stateRelativeToNewBody,
        double epoch,
        int newBodyRefId) =>
        ElementsFromState(muNew, stateRelativeToNewBody, epoch, newBodyRefId);

    private static void ValidateConic(double mu, OrbitalElements elements)
    {
        if (mu <= 0)
            throw new ArgumentOutOfRangeException(nameof(mu));
        if (elements.Eccentricity < 0)
            throw new ArgumentOutOfRangeException(nameof(elements), "Eccentricity must be ≥ 0.");

        if (elements.Eccentricity < 1.0 - OrbitalMath.DegenerateEpsilon)
        {
            if (elements.SemiMajorAxis <= 0)
                throw new ArgumentOutOfRangeException(nameof(elements), "Elliptical SMA must be positive.");
        }
        else if (elements.Eccentricity > 1.0 + OrbitalMath.DegenerateEpsilon)
        {
            if (elements.SemiMajorAxis >= 0)
                throw new ArgumentOutOfRangeException(nameof(elements), "Hyperbolic SMA must be negative.");
        }
        else if (!IsNearParabolic(elements))
        {
            // e ≈ 1 with a modest |a| is a radial orbit, which no Kepler solver here handles.
            throw new ArgumentOutOfRangeException(nameof(elements), "Radial e ≈ 1 is not supported.");
        }
        // Near-parabolic (|e − 1| ≤ ε, |a| huge): handled by StateFromParabolic, a is only the carrier of p = a(1 − e²).
    }

    /// <summary>The smallest |a| that counts as near-parabolic rather than radial when |e − 1| ≤ ε (a parabola's p is at least a body radius, so |a| = p/(1 − e²) is at least 1e15 m).</summary>
    public const double NearParabolicMinSemiMajorAxis = 1e13;

    /// <summary>The eccentricity stored for a state whose conic is within ε of a parabola (the unbound side, inside the ε window of <see cref="OrbitalMath.DegenerateEpsilon"/>).</summary>
    public const double NearParabolicEccentricity = 1.0 + 0.5 * OrbitalMath.DegenerateEpsilon;

    /// <summary>True when the conic is within ε of a parabola (no Kepler solver is well conditioned there).</summary>
    public static bool IsNearParabolic(OrbitalElements elements) =>
        System.Math.Abs(elements.Eccentricity - 1.0) <= OrbitalMath.DegenerateEpsilon
        && System.Math.Abs(elements.SemiMajorAxis) >= NearParabolicMinSemiMajorAxis;

    /// <summary>
    /// Parabolic state (Barker's equation, closed form) at <paramref name="tau"/> seconds after periapsis, with p = |a|·|1 − e²| (exact for the stored representative
    /// conic). The error against the true conic is of order |e − 1| ≤ ε.
    /// </summary>
    private static StateVector StateFromParabolic(double mu, OrbitalElements el, double tau)
    {
        var p = System.Math.Abs(el.SemiMajorAxis * ((1.0 - el.Eccentricity) * (1.0 + el.Eccentricity)));
        if (!(p > 0) || double.IsInfinity(p))
            throw new ArgumentOutOfRangeException(nameof(el), "Near-parabolic elements need a finite non-zero semi-latus rectum.");
        // D + D³/3 = s  =>  D = w − 1/w with w³ = (3s + √(9s² + 4)) / 2.
        var s = 2.0 * tau * System.Math.Sqrt(mu / (p * p * p));
        var w = System.Math.Cbrt(s >= 0 ? (3.0 * s + System.Math.Sqrt(9.0 * s * s + 4.0)) * 0.5 : 2.0 / (-3.0 * s + System.Math.Sqrt(9.0 * s * s + 4.0)));
        var d = w - 1.0 / w;
        var onePlusD2 = 1.0 + d * d;
        var rP = new Vec3(p * (1.0 - d * d) * 0.5, p * d, 0);
        var k = System.Math.Sqrt(mu / p);
        var vP = new Vec3(-k * 2.0 * d / onePlusD2, k * 2.0 / onePlusD2, 0);
        return RotateState(rP, vP, el);
    }

    /// <summary>Newton-Raphson solution of M = E − e sin E.</summary>
    public static double SolveKeplerElliptical(double meanAnomaly, double eccentricity, int maxIterations = 50)
    {
        meanAnomaly = OrbitalMath.WrapTwoPi(meanAnomaly);
        var E = eccentricity < 0.8 ? meanAnomaly : System.Math.PI;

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

    /// <summary>Newton-Raphson solution of M = e sinh F − F.</summary>
    public static double SolveKeplerHyperbolic(double meanAnomaly, double eccentricity, int maxIterations = 80)
    {
        // Initial guess (Vallado-style)
        var F = System.Math.Log(2.0 * System.Math.Abs(meanAnomaly) / eccentricity + 1.8);
        if (meanAnomaly < 0)
            F = -F;

        for (var i = 0; i < maxIterations; i++)
        {
            var sinhF = System.Math.Sinh(F);
            var coshF = System.Math.Cosh(F);
            var f = eccentricity * sinhF - F - meanAnomaly;
            var fp = eccentricity * coshF - 1.0;
            var dF = f / fp;
            F -= dF;
            if (System.Math.Abs(dF) < 1e-14)
                break;
        }

        return F;
    }

    private static StateVector StateFromEllipticAnomaly(double mu, OrbitalElements el, double E)
    {
        var a = el.SemiMajorAxis;
        var e = el.Eccentricity;
        var cosE = System.Math.Cos(E);
        var sinE = System.Math.Sin(E);
        var sqrtOneMe2 = System.Math.Sqrt(1.0 - e * e);

        var xP = a * (cosE - e);
        var yP = a * sqrtOneMe2 * sinE;
        var rP = new Vec3(xP, yP, 0);

        var n = MeanMotion(mu, a);
        var factor = (a * a * n) / rP.Magnitude;
        var vP = new Vec3(-factor * sinE, factor * sqrtOneMe2 * cosE, 0);

        return RotateState(rP, vP, el);
    }

    private static StateVector StateFromHyperbolicAnomaly(double mu, OrbitalElements el, double F)
    {
        var a = el.SemiMajorAxis; // negative
        var e = el.Eccentricity;
        var coshF = System.Math.Cosh(F);
        var sinhF = System.Math.Sinh(F);
        var sqrtEm1 = System.Math.Sqrt(e * e - 1.0);
        var absA = -a;

        // Perifocal with |a|: x = |a|(e − cosh F), y = |a|√(e²−1) sinh F
        var xP = absA * (e - coshF);
        var yP = absA * sqrtEm1 * sinhF;
        var rP = new Vec3(xP, yP, 0);

        // v = √(μ/|a|) / (e cosh F − 1) · (−sinh F, √(e²−1) cosh F)
        var sqrtMuOverAbsA = System.Math.Sqrt(mu / absA);
        var denom = e * coshF - 1.0;
        var vP = new Vec3(
            -sqrtMuOverAbsA * sinhF / denom,
            sqrtMuOverAbsA * sqrtEm1 * coshF / denom,
            0);

        return RotateState(rP, vP, el);
    }

    private static StateVector RotateState(Vec3 rP, Vec3 vP, OrbitalElements el)
    {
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

    private static double Asinh(double x) =>
        System.Math.Log(x + System.Math.Sqrt(x * x + 1.0));

    private static double Acosh(double x)
    {
        if (x < 1.0)
            x = 1.0;
        return System.Math.Log(x + System.Math.Sqrt(x * x - 1.0));
    }
}
