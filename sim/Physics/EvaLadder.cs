// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// An oriented box a person can hold on to (plan 214, docs/28): centre, three unit axes and half extents, all in one frame
/// (the caller chooses: a vessel's body frame, or inertial). <see cref="Climb"/> is the axis the person moves along;
/// <see cref="SideA"/> and <see cref="SideB"/> are the other two.
/// </summary>
public readonly record struct LadderVolume(
    Vec3 Centre,
    Vec3 Climb,
    Vec3 SideA,
    Vec3 SideB,
    double HalfLength,
    double HalfWidthA,
    double HalfWidthB)
{
    /// <summary>The point on the climb axis at <paramref name="t"/> metres from the centre.</summary>
    public Vec3 AxisPoint(double t) => Centre + Climb * t;

    /// <summary>The unit direction of face <paramref name="face"/>: 0 is +SideA, 1 is -SideA, 2 is +SideB, 3 is -SideB.</summary>
    public Vec3 FaceDirection(int face) => face switch
    {
        0 => SideA,
        1 => -SideA,
        2 => SideB,
        _ => -SideB,
    };

    /// <summary>How far the box reaches out along face <paramref name="face"/> from its axis, m.</summary>
    public double FaceHalfWidth(int face) => face < 2 ? HalfWidthA : HalfWidthB;

    /// <summary>The same volume carried through <paramref name="transform"/> (a rotation then a translation).</summary>
    public LadderVolume Transformed(Quat rotation, Vec3 translation) => new(
        translation + rotation.Rotate(Centre),
        rotation.Rotate(Climb),
        rotation.Rotate(SideA),
        rotation.Rotate(SideB),
        HalfLength, HalfWidthA, HalfWidthB);

    /// <summary>The volume with every x negated (the mirror between the sim's body frame and the drawn one, docs/23 §1.2).</summary>
    public LadderVolume MirroredX() => new(
        new Vec3(-Centre.X, Centre.Y, Centre.Z),
        new Vec3(-Climb.X, Climb.Y, Climb.Z),
        new Vec3(-SideA.X, SideA.Y, SideA.Z),
        new Vec3(-SideB.X, SideB.Y, SideB.Z),
        HalfLength, HalfWidthA, HalfWidthB);
}

/// <summary>
/// A person holding a ladder (plan 214): which vessel (by name), which part and which of its ladders, where along the axis,
/// and on which side of the box they stand. Kept on the person's world record so it saves, loads and survives the index
/// shuffles of a control switch. The host is looked up by name and part each step, never by index.
/// </summary>
/// <param name="HostName">The name of the vessel holding the ladder.</param>
/// <param name="PartInstanceId">The part carrying it.</param>
/// <param name="LadderIndex">Which of the part's ladders (<c>PartLadders.Boxes</c> order).</param>
/// <param name="AxisPosition">Metres from the box centre along its climb axis.</param>
/// <param name="Face">The side the person stands on: <see cref="LadderVolume.FaceDirection"/>.</param>
public readonly record struct EvaLadderHold(string HostName, string PartInstanceId, int LadderIndex, double AxisPosition, int Face);

/// <summary>
/// Pure ladder rules for a person outside (plan 214, docs/28). <b>Every constant is our own tuning choice [H].</b> The
/// geometry (boxes, axes) is read from the models; the reach, speeds and gaps are not in any data file.
/// </summary>
public static class EvaLadder
{
    /// <summary>How near a ladder box the person's centre must be to grab it, m. [H]</summary>
    public const double GrabReachMetres = 1.0;

    /// <summary>Climbing speed, m/s. [H]</summary>
    public const double ClimbSpeedMetresPerSecond = 0.6;

    /// <summary>
    /// Largest gap between the ends of two ladders that still counts as touching, m. [H] Chosen from the corpus: the
    /// two ladder pairs a part is built to join have end gaps of 0.133 and 0.303 m and the next smallest gap between
    /// ladders on one part is 0.357 m (docs/28 §4).
    /// </summary>
    public const double TransferGapMetres = 0.33;

    /// <summary>Speed away from the ladder given by a jump, m/s. [H]</summary>
    public const double JumpSpeedMetresPerSecond = 1.0;

    /// <summary>Gap between the person's centre and the ladder face while holding, beyond the person's radius, m. [H]</summary>
    public const double HoldClearanceMetres = 0.05;

    /// <summary>Distance from <paramref name="point"/> to the volume (0 inside).</summary>
    public static double DistanceTo(in LadderVolume volume, Vec3 point)
    {
        var d = point - volume.Centre;
        var x = System.Math.Max(0.0, System.Math.Abs(Vec3.Dot(d, volume.Climb)) - volume.HalfLength);
        var y = System.Math.Max(0.0, System.Math.Abs(Vec3.Dot(d, volume.SideA)) - volume.HalfWidthA);
        var z = System.Math.Max(0.0, System.Math.Abs(Vec3.Dot(d, volume.SideB)) - volume.HalfWidthB);
        return System.Math.Sqrt(x * x + y * y + z * z);
    }

    /// <summary>Position along the climb axis of the point nearest <paramref name="point"/>, clamped to the box.</summary>
    public static double AxisPositionNear(in LadderVolume volume, Vec3 point) =>
        System.Math.Clamp(Vec3.Dot(point - volume.Centre, volume.Climb), -volume.HalfLength, volume.HalfLength);

    /// <summary>
    /// The side of the box nearest the direction from the axis to <paramref name="point"/>: the face the person will stand
    /// on. A point on the axis picks face 0.
    /// </summary>
    public static int FaceToward(in LadderVolume volume, Vec3 point)
    {
        var d = point - volume.AxisPoint(AxisPositionNear(volume, point));
        var best = 0;
        var bestDot = double.NegativeInfinity;
        for (var f = 0; f < 4; f++)
        {
            var dot = Vec3.Dot(d, volume.FaceDirection(f));
            if (dot > bestDot + 1e-12)
            {
                bestDot = dot;
                best = f;
            }
        }
        return best;
    }

    /// <summary>
    /// Where the person's centre is while holding at <paramref name="axisPosition"/> on <paramref name="face"/>: on the axis, out
    /// from the face by the person's radius and <see cref="HoldClearanceMetres"/>.
    /// </summary>
    public static Vec3 HoldPoint(in LadderVolume volume, double axisPosition, int face, double personRadiusMetres)
    {
        var t = System.Math.Clamp(axisPosition, -volume.HalfLength, volume.HalfLength);
        return volume.AxisPoint(t) + volume.FaceDirection(face) * (volume.FaceHalfWidth(face) + personRadiusMetres + HoldClearanceMetres);
    }

    /// <summary>
    /// Move along the axis: <paramref name="axisPosition"/> plus <paramref name="input"/> (-1 to 1, positive along
    /// <paramref name="direction"/>) times the climb speed times <paramref name="deltaTime"/>, clamped to the box.
    /// <paramref name="direction"/> is +1 when positive input climbs toward +Climb and -1 when it climbs toward -Climb.
    /// <paramref name="reachedEnd"/> is +1 or -1 when the move was stopped by that end, else 0.
    /// </summary>
    public static double Climb(double axisPosition, double input, int direction, double deltaTime, double halfLength, out int reachedEnd)
    {
        var next = axisPosition + System.Math.Clamp(input, -1.0, 1.0) * direction * ClimbSpeedMetresPerSecond * deltaTime;
        reachedEnd = 0;
        if (next >= halfLength)
        {
            next = halfLength;
            reachedEnd = input * direction > 0 ? 1 : 0;
        }
        else if (next <= -halfLength)
        {
            next = -halfLength;
            reachedEnd = input * direction < 0 ? -1 : 0;
        }
        return next;
    }

    /// <summary>
    /// A ladder (other than <paramref name="current"/>) with an end within <see cref="TransferGapMetres"/> of the end
    /// <paramref name="end"/> (+1 or -1) of <paramref name="current"/>. Returns its index in <paramref name="volumes"/>, the
    /// end of it that is nearest (+1 or -1), or -1 when there is none. The nearest wins.
    /// </summary>
    public static int FindTransfer(IReadOnlyList<LadderVolume> volumes, int current, int end, out int otherEnd)
    {
        otherEnd = 0;
        var from = volumes[current].AxisPoint(end * volumes[current].HalfLength);
        var best = -1;
        var bestGap = TransferGapMetres;
        for (var i = 0; i < volumes.Count; i++)
        {
            if (i == current)
                continue;
            foreach (var sign in new[] { -1, 1 })
            {
                var gap = (volumes[i].AxisPoint(sign * volumes[i].HalfLength) - from).Magnitude;
                if (gap <= bestGap)
                {
                    bestGap = gap;
                    best = i;
                    otherEnd = sign;
                }
            }
        }
        return best;
    }
}
