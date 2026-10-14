// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Math;

/// <summary>
/// Presentation-boundary float3 (camera-local). Not used for authoritative state.
/// </summary>
public readonly struct Float3 : IEquatable<Float3>
{
    public float X { get; }
    public float Y { get; }
    public float Z { get; }

    public Float3(float x, float y, float z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public float SqrMagnitude => X * X + Y * Y + Z * Z;
    public float Magnitude => System.MathF.Sqrt(SqrMagnitude);

    public static Float3 operator -(Float3 a, Float3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public bool Equals(Float3 other) =>
        X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

    public override bool Equals(object? obj) => obj is Float3 other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(X, Y, Z);
    public override string ToString() => $"({X}, {Y}, {Z})";
}
