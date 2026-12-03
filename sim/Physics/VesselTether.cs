// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>Plan 1754: what a link between two bodies does. A rope pulls only when stretched past its rest length; a rigid link holds the distance both ways.</summary>
public enum TetherKind
{
    /// <summary>Slack is free: the bodies may come closer, and the link acts only when the distance would exceed its rest length.</summary>
    Rope,

    /// <summary>The distance is held at the rest length whichever way the bodies move.</summary>
    Rigid,
}

/// <summary>
/// Plan 1754: one body the link acts on, as the solver reads and writes it. Point masses: the link acts at the body's position (its centre of mass) and
/// changes no spin [H], so a link between two craft pulls their centres together and does not turn them.
/// </summary>
public struct TetherBody
{
    /// <summary>Position, m.</summary>
    public Vec3 Position;

    /// <summary>Velocity, m/s.</summary>
    public Vec3 Velocity;

    /// <summary>The reciprocal of the mass, 1/kg. Zero holds the body in place (an anchor).</summary>
    public double InverseMass;
}

/// <summary>
/// Plan 1754: a constraint between two bodies of different vessels (a winch cable, a strut between craft). Engine-neutral (ADR-019): it names no mod.
/// <para>
/// The solve is an impulse on the relative velocity along the line plus a projection of the position error, so it is exact for one link in one call and
/// does not integrate a stiff spring (a spring would need a step far below the physics tick). Call <see cref="Solve"/> once per tick after both bodies
/// have moved; with several links on one body, call each of them once per pass and repeat the passes.
/// </para>
/// </summary>
public sealed class VesselTether
{
    /// <summary>Distances below this are treated as coincident: no direction, so no force (m).</summary>
    public const double MinimumLength = 1e-9;

    /// <summary>Creates a link of the given kind and rest length.</summary>
    public VesselTether(TetherKind kind, double restLength)
    {
        Kind = kind;
        RestLength = ClampRest(restLength);
    }

    /// <summary>Rope or rigid.</summary>
    public TetherKind Kind { get; }

    /// <summary>The length the link holds (rope: the longest distance it allows), m. A winch changes it with <see cref="Reel"/>.</summary>
    public double RestLength { get; private set; }

    /// <summary>Sets the rest length, m (never below zero).</summary>
    public void SetRestLength(double metres) => RestLength = ClampRest(metres);

    /// <summary>A winch: shortens (positive rate) or pays out (negative rate) the link over <paramref name="seconds"/>, m/s.</summary>
    public void Reel(double metresPerSecond, double seconds) => RestLength = ClampRest(RestLength - metresPerSecond * seconds);

    /// <summary>
    /// Applies the link to a pair of bodies. Returns the magnitude of the impulse applied along the line (N s, per tick); the tension is that divided by
    /// the tick length. Zero when a rope is slack or the bodies are coincident.
    /// </summary>
    public double Solve(ref TetherBody a, ref TetherBody b)
    {
        var w = a.InverseMass + b.InverseMass;
        if (w <= 0)
            return 0;
        var offset = b.Position - a.Position;
        var length = offset.Magnitude;
        if (length < MinimumLength)
            return 0;
        var n = offset / length;
        var stretch = length - RestLength;
        if (Kind == TetherKind.Rope && stretch <= 0)
            return 0;

        // Velocity: the relative speed along the line must not grow the distance (rope, stretched) or change it at all (rigid).
        var closing = Vec3.Dot(b.Velocity - a.Velocity, n);
        double impulse = 0;
        if (Kind == TetherKind.Rigid || closing > 0)
        {
            impulse = -closing / w;
            b.Velocity += n * (impulse * b.InverseMass);
            a.Velocity -= n * (impulse * a.InverseMass);
        }

        // Position: project the distance back onto the rest length, split by the inverse masses (all of it to the one free body when the other is an anchor).
        var correction = stretch;
        a.Position += n * (correction * a.InverseMass / w);
        b.Position -= n * (correction * b.InverseMass / w);
        return System.Math.Abs(impulse);
    }

    private static double ClampRest(double metres) => double.IsNaN(metres) || metres < 0 ? 0 : metres;
}
