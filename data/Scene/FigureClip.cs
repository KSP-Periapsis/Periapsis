// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Scene;

/// <summary>Which transform property a figure curve drives.</summary>
public enum FigureCurveKind
{
    Position = 0,
    Rotation = 1,
    Scale = 2,
}

/// <summary>
/// One keyframed curve of a legacy clip (docs/30 section 5.1): the values of one node's local position (3 floats), rotation (a quaternion x, y, z, w) or scale (3 floats) over time,
/// with the two tangents of each key. Between keys the value is the cubic Hermite spline of the two keys' values and the outgoing and incoming slopes; an infinite slope holds
/// the earlier key's value (a stepped curve).
/// </summary>
public sealed class FigureCurve
{
    public FigureCurve(string path, FigureCurveKind kind, int dimension, float[] times, float[] values, float[] inSlopes, float[] outSlopes)
    {
        Path = path;
        Kind = kind;
        Dimension = dimension;
        Times = times;
        Values = values;
        InSlopes = inSlopes;
        OutSlopes = outSlopes;
    }

    /// <summary>The node, as the <c>/</c>-joined names relative to the node that owns the animation (empty: that node).</summary>
    public string Path { get; }

    public FigureCurveKind Kind { get; }

    /// <summary>3 for position and scale, 4 for rotation.</summary>
    public int Dimension { get; }

    /// <summary>Key times, seconds.</summary>
    public float[] Times { get; }

    /// <summary>Key values, <see cref="Dimension"/> floats per key.</summary>
    public float[] Values { get; }

    /// <summary>Incoming slope per key, <see cref="Dimension"/> floats per key.</summary>
    public float[] InSlopes { get; }

    /// <summary>Outgoing slope per key, <see cref="Dimension"/> floats per key.</summary>
    public float[] OutSlopes { get; }

    public int KeyCount => Times.Length;

    /// <summary>Writes the curve's value at <paramref name="time"/> (clamped to the first and last key) into <paramref name="result"/>, <see cref="Dimension"/> floats. A rotation comes out normalised.</summary>
    public void Evaluate(float time, Span<float> result)
    {
        var n = Times.Length;
        var d = Dimension;
        if (n == 0)
        {
            for (var c = 0; c < d; c++)
                result[c] = 0;
            return;
        }

        if (n == 1 || time <= Times[0])
        {
            Copy(0, result);
        }
        else if (time >= Times[n - 1])
        {
            Copy(n - 1, result);
        }
        else
        {
            // The key at or before the time (binary search: a long clip has hundreds of keys).
            int lo = 0, hi = n - 1;
            while (hi - lo > 1)
            {
                var mid = (lo + hi) >> 1;
                if (Times[mid] <= time)
                    lo = mid;
                else
                    hi = mid;
            }
            var dt = Times[hi] - Times[lo];
            var t = dt > 1e-9f ? (time - Times[lo]) / dt : 0f;
            var t2 = t * t;
            var t3 = t2 * t;
            var h00 = 2 * t3 - 3 * t2 + 1;
            var h10 = t3 - 2 * t2 + t;
            var h01 = -2 * t3 + 3 * t2;
            var h11 = t3 - t2;
            for (var c = 0; c < d; c++)
            {
                var v0 = Values[lo * d + c];
                var v1 = Values[hi * d + c];
                var m0 = OutSlopes[lo * d + c];
                var m1 = InSlopes[hi * d + c];
                if (float.IsInfinity(m0) || float.IsInfinity(m1) || float.IsNaN(m0) || float.IsNaN(m1))
                    result[c] = v0;
                else
                    result[c] = h00 * v0 + h10 * dt * m0 + h01 * v1 + h11 * dt * m1;
            }
        }

        if (Kind == FigureCurveKind.Rotation)
        {
            var len = MathF.Sqrt(result[0] * result[0] + result[1] * result[1] + result[2] * result[2] + result[3] * result[3]);
            if (len > 1e-6f)
            {
                for (var c = 0; c < 4; c++)
                    result[c] /= len;
            }
            else
            {
                result[0] = result[1] = result[2] = 0;
                result[3] = 1;
            }
        }
    }

    private void Copy(int key, Span<float> result)
    {
        for (var c = 0; c < Dimension; c++)
            result[c] = Values[key * Dimension + c];
    }
}

/// <summary>
/// One legacy animation clip of the crew figure (docs/30 section 5): a name, a playback rate, the clip's own wrap mode, and the keyframed curves of the nodes it drives. Only the keyframed
/// transform curves are kept; the clip's muscle and binding blocks (empty in a legacy clip) are skipped.
/// </summary>
public sealed class FigureClip
{
    public FigureClip(string name, float sampleRate, int wrapMode, IReadOnlyList<FigureCurve> curves, float? length = null)
    {
        Name = name;
        SampleRate = sampleRate;
        WrapMode = wrapMode;
        Curves = curves;
        Length = length ?? Length0(curves);
    }

    /// <summary>For a clip read from a non-legacy clip: its own loop flag (<c>m_LoopTime</c>); false for a legacy clip.</summary>
    public bool LoopFlag { get; init; }

    /// <summary>The clip's float curves (plan 398: a property of a component or material, by name; none on a crew figure clip). Not played by <see cref="FigureAnimator"/>.</summary>
    public IReadOnlyList<FigureFloatCurve> FloatCurves { get; init; } = Array.Empty<FigureFloatCurve>();

    private static float Length0(IReadOnlyList<FigureCurve> curves)
    {
        var length = 0f;
        foreach (var curve in curves)
        {
            if (curve.KeyCount > 0)
                length = Math.Max(length, curve.Times[curve.KeyCount - 1]);
        }
        return length;
    }

    public string Name { get; }

    /// <summary>Frames per second the clip was authored at.</summary>
    public float SampleRate { get; }

    /// <summary>The clip's own wrap mode: 0 default, 1 once, 2 loop, 4 ping-pong, 8 clamp forever (public engine meanings; docs/30 section 4 `[P]`).</summary>
    public int WrapMode { get; }

    public IReadOnlyList<FigureCurve> Curves { get; }

    /// <summary>The largest key time over all curves, seconds.</summary>
    public float Length { get; }
}

/// <summary>
/// One float curve of a legacy clip (docs/30 section 5.1, docs/17 section 8.5): the value of a named property over time on the node at <see cref="Path"/>
/// (relative to the animation's owner), on the component of class <see cref="ClassId"/> (a public engine class id).
/// </summary>
/// <param name="Path">The node, as the <c>/</c>-joined names relative to the node that owns the animation (empty: that node).</param>
/// <param name="Attribute">The property name as the clip stores it.</param>
/// <param name="ClassId">The engine class id of the component the property is on.</param>
/// <param name="Curve">The keyframed values (dimension 1).</param>
public sealed record FigureFloatCurve(string Path, string Attribute, int ClassId, FigureCurve Curve);

/// <summary>Parses the legacy <c>AnimationClip</c> (classId 74) layout of docs/30 section 5.1 and the <c>Animation</c> component (classId 111) of section 4.</summary>
public static partial class FigureClipParser
{
    /// <summary>The class id of an AnimationClip object.</summary>
    public const int AnimationClipClassId = 74;

    /// <summary>The class id of an Animation component.</summary>
    public const int AnimationComponentClassId = 111;

    /// <summary>
    /// Parses a clip's name, sample rate, wrap mode and keyframed transform curves. Returns null when the bytes do not fit the layout (a count out of range or a read past the end).
    /// Compressed rotation, Euler and object-reference curves are walked past; none occurs in a figure clip (docs/30 section 5.1). Float curves are kept in <see cref="FigureClip.FloatCurves"/> (plan 398).
    /// </summary>
    public static FigureClip? ParseClip(byte[] data)
    {
        try
        {
            var r = new Reader(data);
            return ParseLegacyPart(ref r, out _);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>Walks the head of a clip (name, flags, the keyframed curve vectors, rate, wrap), leaving the reader at the bounds that follow.</summary>
    private static FigureClip ParseLegacyPart(ref Reader r, out bool legacy)
    {
        {
            var name = r.String();
            legacy = r.U8() != 0;
            r.U8(); // compressed
            r.U8(); // high quality
            r.Align();
            var curves = new List<FigureCurve>();
            var n = r.Count();
            for (var i = 0; i < n; i++)
                curves.Add(ReadCurve(ref r, 4, FigureCurveKind.Rotation));
            n = r.Count(); // compressed rotation curves
            for (var i = 0; i < n; i++)
            {
                r.String();
                SkipPacked(ref r, false, true);
                SkipPacked(ref r, false, false);
                SkipPacked(ref r, true, true);
                r.I32();
                r.I32();
            }
            n = r.Count(); // Euler curves
            for (var i = 0; i < n; i++)
                ReadCurve(ref r, 3, FigureCurveKind.Position);
            n = r.Count();
            for (var i = 0; i < n; i++)
                curves.Add(ReadCurve(ref r, 3, FigureCurveKind.Position));
            n = r.Count();
            for (var i = 0; i < n; i++)
                curves.Add(ReadCurve(ref r, 3, FigureCurveKind.Scale));
            n = r.Count(); // float curves: curve, attribute, path, script pointer, class id
            var floats = new List<FigureFloatCurve>();
            for (var i = 0; i < n; i++)
            {
                var floatCurve = ReadCurve(ref r, 1, FigureCurveKind.Position, keep: false);
                var attribute = r.String();
                var floatPath = r.String();
                r.Skip(12);
                var classId = r.I32();
                floats.Add(new FigureFloatCurve(floatPath, attribute, classId, floatCurve));
            }
            n = r.Count(); // object-reference curves
            for (var i = 0; i < n; i++)
            {
                var keys = r.Count();
                r.Skip(keys * 16);
                r.String();
                r.String();
                r.I32();
                r.Skip(12);
            }
            var rate = r.F();
            var wrap = r.I32();
            return new FigureClip(name, rate, wrap, curves) { FloatCurves = floats };
        }
    }

    /// <summary>The clip pointers of an Animation component, in slot order: (file id, path id), a null slot being (0, 0).</summary>
    public static IReadOnlyList<(int FileId, long PathId)> ParseAnimationClipSlots(byte[] data)
    {
        // m_GameObject (12), m_Enabled + align (4), m_Animation (12), then the slot vector.
        var r = new Reader(data) { Position = 28 };
        var n = r.Count();
        var slots = new List<(int, long)>(n);
        for (var i = 0; i < n; i++)
            slots.Add((r.I32(), r.I64()));
        return slots;
    }

    private static FigureCurve ReadCurve(ref Reader r, int dimension, FigureCurveKind kind, bool keep = true)
    {
        var n = r.Count();
        var times = new float[n];
        var values = new float[n * dimension];
        var inSlopes = new float[n * dimension];
        var outSlopes = new float[n * dimension];
        for (var i = 0; i < n; i++)
        {
            times[i] = r.F();
            for (var c = 0; c < dimension; c++)
                values[i * dimension + c] = r.F();
            for (var c = 0; c < dimension; c++)
                inSlopes[i * dimension + c] = r.F();
            for (var c = 0; c < dimension; c++)
                outSlopes[i * dimension + c] = r.F();
            r.I32(); // weighted mode
            r.Skip(8 * dimension); // in and out weights
        }
        r.I32(); // pre-infinity
        r.I32(); // post-infinity
        r.I32(); // rotation order
        // Keyframed transform curves end with the node path; the float curve case reads its own strings.
        var path = keep ? r.String() : "";
        return new FigureCurve(path, kind, dimension, times, values, inSlopes, outSlopes);
    }

    private static void SkipPacked(ref Reader r, bool withRange, bool withBitSize)
    {
        r.U32(); // item count
        if (withRange)
        {
            r.F();
            r.F();
        }
        var n = r.Count();
        r.Skip(n);
        r.Align();
        if (withBitSize)
        {
            r.U8();
            r.Align();
        }
    }

    private ref struct Reader
    {
        private readonly byte[] _data;
        public int Position;

        public Reader(byte[] data)
        {
            _data = data;
            Position = 0;
        }

        private void Need(long n)
        {
            if (n < 0 || Position + n > _data.Length)
                throw new InvalidDataException("clip data ends early");
        }

        public int I32()
        {
            Need(4);
            var v = BitConverter.ToInt32(_data, Position);
            Position += 4;
            return v;
        }

        public uint U32() => (uint)I32();

        public long I64()
        {
            Need(8);
            var v = BitConverter.ToInt64(_data, Position);
            Position += 8;
            return v;
        }

        public float F()
        {
            Need(4);
            var v = BitConverter.ToSingle(_data, Position);
            Position += 4;
            return v;
        }

        public byte U8()
        {
            Need(1);
            return _data[Position++];
        }

        public void Skip(long n)
        {
            Need(n);
            Position += (int)n;
        }

        public void Align()
        {
            if (Position % 4 != 0)
                Position += 4 - Position % 4;
        }

        public int Count()
        {
            var n = I32();
            if (n < 0 || n > 10_000_000)
                throw new InvalidDataException("count out of range");
            return n;
        }

        public string String()
        {
            var n = Count();
            if (n > 4096)
                throw new InvalidDataException("string too long");
            Need(n);
            var s = Encoding.ASCII.GetString(_data, Position, n);
            Position += n;
            Align();
            return s;
        }
    }
}
