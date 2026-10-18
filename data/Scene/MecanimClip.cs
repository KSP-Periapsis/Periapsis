// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Scene;

/// <summary>The standard CRC-32 (IEEE 802.3, reflected polynomial 0xEDB88320, init and final XOR 0xFFFFFFFF) that a non-legacy clip binds its curves to nodes by (docs/30 section 5.4).</summary>
public static class PathHash
{
    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320u : c >> 1;
            table[i] = c;
        }
        return table;
    }

    /// <summary>The CRC-32 of the ASCII bytes of a node path (<c>/</c>-joined names relative to the animated root; the root's own path is empty and hashes to 0).</summary>
    public static uint Crc32(string path)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in Encoding.ASCII.GetBytes(path))
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }
}

/// <summary>One <c>GenericBinding</c> of a non-legacy clip (docs/30 section 5.4): which node (by path hash), which property, and the curves it consumes.</summary>
/// <param name="PathHash">CRC-32 of the node path.</param>
/// <param name="Attribute">For a transform (<paramref name="TypeId"/> 4): 1 position, 2 rotation, 3 scale (`[P]`).</param>
/// <param name="TypeId">Unity class id of the bound component: 4 a transform, 95 an animator-level value, 212 a sprite swap.</param>
/// <param name="FirstCurve">Index of the binding's first curve in the clip's global curve order (streamed, dense, constant).</param>
/// <param name="Width">Curves consumed: 3 position, 4 rotation, 3 scale, 1 otherwise.</param>
public readonly record struct MecanimBinding(uint PathHash, uint Attribute, int TypeId, int FirstCurve, int Width)
{
    public bool IsTransform => TypeId == 4 && Attribute is 1 or 2 or 3;
}

/// <summary>
/// A non-legacy ("mecanim") animation clip (docs/30 section 5.5): the value blocks the clip stores as streamed cubic keys, dense samples and constants, plus the binding list. The
/// global curve order is streamed first, then dense, then constant; each binding takes its curves in order. Nothing here is a node transform until <see cref="ToFigureClip"/> binds
/// the path hashes to a figure's nodes.
/// </summary>
public sealed class MecanimClip
{
    /// <summary>The time of the opening and closing sentinel frames (docs/30 section 5.5): <c>-float.MaxValue</c> and +infinity.</summary>
    private const float SentinelLimit = 1e30f;

    private readonly float[][] _streamedTimes;
    private readonly float[][] _streamedCoefficients;

    public MecanimClip(string name, float startTime, float stopTime, bool loopTime, float sampleRate, IReadOnlyList<MecanimBinding> bindings,
        float[][] streamedTimes, float[][] streamedCoefficients, int denseCurves, int denseFrames, float denseRate, float denseBegin, float[] denseSamples,
        float[] constants, (float Start, float Stop)[] valueDelta)
    {
        Name = name;
        StartTime = startTime;
        StopTime = stopTime;
        LoopTime = loopTime;
        SampleRate = sampleRate;
        Bindings = bindings;
        _streamedTimes = streamedTimes;
        _streamedCoefficients = streamedCoefficients;
        DenseCurves = denseCurves;
        DenseFrames = denseFrames;
        DenseRate = denseRate;
        DenseBegin = denseBegin;
        DenseSamples = denseSamples;
        Constants = constants;
        ValueDelta = valueDelta;
    }

    public string Name { get; }
    public float StartTime { get; }
    public float StopTime { get; }

    /// <summary>The clip's own loop flag (`m_LoopTime`, docs/30 section 5.3 `[P]`).</summary>
    public bool LoopTime { get; }

    public float SampleRate { get; }
    public IReadOnlyList<MecanimBinding> Bindings { get; }

    /// <summary>Playback length, seconds.</summary>
    public float Length => StopTime - StartTime;

    public int StreamedCurves => _streamedTimes.Length;
    public int DenseCurves { get; }
    public int DenseFrames { get; }
    public float DenseRate { get; }
    public float DenseBegin { get; }

    /// <summary>Dense samples, frame-major: sample (frame, curve) at <c>frame * DenseCurves + curve</c>.</summary>
    public float[] DenseSamples { get; }

    /// <summary>One value per constant curve.</summary>
    public float[] Constants { get; }

    /// <summary>Each curve's first and last value, as the clip stores them apart from the sample blocks (the oracle of docs/30 section 5.5).</summary>
    public (float Start, float Stop)[] ValueDelta { get; }

    /// <summary>Streamed + dense + constant curves.</summary>
    public int CurveCount => StreamedCurves + DenseCurves + Constants.Length;

    /// <summary>Sum of the binding widths (equals <see cref="CurveCount"/> on every clip of the corpus).</summary>
    public int BindingWidth
    {
        get
        {
            var w = 0;
            foreach (var b in Bindings)
                w += b.Width;
            return w;
        }
    }

    /// <summary>The number of keys of a streamed curve, sentinels included.</summary>
    public int StreamedKeyCount(int curve) => _streamedTimes[curve].Length;

    /// <summary>The value of curve <paramref name="curve"/> (global index) at <paramref name="time"/> seconds. Held at the first and last sample outside the clip.</summary>
    public float Evaluate(int curve, float time)
    {
        var s = StreamedCurves;
        if (curve < s)
            return EvaluateStreamed(curve, time);
        curve -= s;
        if (curve < DenseCurves)
            return EvaluateDense(curve, time);
        return Constants[curve - DenseCurves];
    }

    private float EvaluateStreamed(int curve, float time)
    {
        var times = _streamedTimes[curve];
        var k = _streamedCoefficients[curve];
        if (times.Length == 0)
            return 0f;
        // The last key at or before the time (keys are sorted; the closing key at +infinity is never at or before a finite time).
        int lo = 0, hi = times.Length;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) >> 1;
            if (times[mid] <= time)
                lo = mid;
            else
                hi = mid;
        }
        var dt = times[lo] < -SentinelLimit ? 0f : time - times[lo];
        var o = lo * 4;
        return ((k[o] * dt + k[o + 1]) * dt + k[o + 2]) * dt + k[o + 3];
    }

    private float EvaluateDense(int curve, float time)
    {
        if (DenseFrames <= 0 || DenseCurves <= 0)
            return 0f;
        var f = (time - DenseBegin) * DenseRate;
        if (f <= 0f || DenseFrames == 1)
            return DenseSamples[curve];
        if (f >= DenseFrames - 1)
            return DenseSamples[(DenseFrames - 1) * DenseCurves + curve];
        var i = (int)f;
        var t = f - i;
        var a = DenseSamples[i * DenseCurves + curve];
        var b = DenseSamples[(i + 1) * DenseCurves + curve];
        return a + (b - a) * t;
    }

    /// <summary>The key times of a curve inside the clip's span (no sentinels), for building keyframed curves.</summary>
    private float[] KeyTimes(int curve)
    {
        var s = StreamedCurves;
        if (curve < s)
        {
            var list = new List<float>();
            foreach (var t in _streamedTimes[curve])
            {
                if (t > -SentinelLimit && t < SentinelLimit)
                    list.Add(t);
            }
            return list.ToArray();
        }
        curve -= s;
        if (curve < DenseCurves)
        {
            var times = new float[Math.Max(DenseFrames, 0)];
            for (var f = 0; f < times.Length; f++)
                times[f] = DenseBegin + f / DenseRate;
            return times;
        }
        return Array.Empty<float>();
    }

    /// <summary>
    /// The clip as a keyframed <see cref="FigureClip"/> that <see cref="FigureAnimator"/> plays: every transform binding whose path hash is that of one of <paramref name="nodePaths"/>
    /// becomes a position, rotation or scale curve on that node. A streamed curve's cubic pieces are reproduced exactly by the Hermite spline of the keys' values and the slopes at both ends of each
    /// piece; the three or four curves of one binding are joined on the union of their key times. Animator-level values (type 95) and sprite swaps are dropped, as are bindings whose hash matches no node.
    /// </summary>
    /// <param name="nodePaths">The figure's node paths (root: empty), <see cref="CrewFigureModel.NodePaths"/>.</param>
    public FigureClip ToFigureClip(IReadOnlyList<string> nodePaths)
    {
        var byHash = new Dictionary<uint, string>();
        foreach (var path in nodePaths)
            byHash.TryAdd(PathHash.Crc32(path), path);

        var curves = new List<FigureCurve>();
        foreach (var binding in Bindings)
        {
            if (!binding.IsTransform || !byHash.TryGetValue(binding.PathHash, out var nodePath))
                continue;
            var kind = binding.Attribute == 1 ? FigureCurveKind.Position : binding.Attribute == 2 ? FigureCurveKind.Rotation : FigureCurveKind.Scale;
            curves.Add(BuildCurve(binding, nodePath, kind));
        }
        return new FigureClip(Name, SampleRate, LoopTime ? 2 : 0, curves, Math.Max(Length, 0f)) { LoopFlag = LoopTime };
    }

    private FigureCurve BuildCurve(MecanimBinding binding, string path, FigureCurveKind kind)
    {
        var dim = binding.Width;
        var union = new SortedSet<float>();
        for (var c = 0; c < dim; c++)
        {
            foreach (var t in KeyTimes(binding.FirstCurve + c))
            {
                if (t >= StartTime - 1e-6f && t <= StopTime + 1e-6f)
                    union.Add(t);
            }
        }
        // A curve without keys in the span (all constant) is one key at the start; a span edge always gets a key so the clip's first and last values are exact.
        union.Add(StartTime);
        if (StopTime > StartTime)
            union.Add(StopTime);
        var times = new float[union.Count];
        union.CopyTo(times);
        var n = times.Length;
        var values = new float[n * dim];
        var inSlopes = new float[n * dim];
        var outSlopes = new float[n * dim];
        for (var c = 0; c < dim; c++)
        {
            for (var i = 0; i < n; i++)
            {
                var t = times[i];
                values[i * dim + c] = Evaluate(binding.FirstCurve + c, t);
                inSlopes[i * dim + c] = Slope(binding.FirstCurve + c, t, true);
                outSlopes[i * dim + c] = Slope(binding.FirstCurve + c, t, false);
            }
        }
        return new FigureCurve(path, kind, dim, times, values, inSlopes, outSlopes);
    }

    /// <summary>The derivative of a curve at <paramref name="time"/>, from the piece ending there (<paramref name="incoming"/>) or the piece starting there.</summary>
    private float Slope(int curve, float time, bool incoming)
    {
        const float Eps = 1e-5f;
        var s = StreamedCurves;
        if (curve < s)
        {
            var times = _streamedTimes[curve];
            var k = _streamedCoefficients[curve];
            if (times.Length == 0)
                return 0f;
            // The piece holding the time: the last key strictly before it when incoming, the last key at or before it otherwise.
            int lo = 0, hi = times.Length;
            while (hi - lo > 1)
            {
                var mid = (lo + hi) >> 1;
                var before = incoming ? times[mid] < time - Eps : times[mid] <= time + Eps;
                if (before)
                    lo = mid;
                else
                    hi = mid;
            }
            if (incoming && times[lo] >= time - Eps)
                return 0f; // before the first piece: held
            var dt = times[lo] < -SentinelLimit ? 0f : time - times[lo];
            var o = lo * 4;
            return (3f * k[o] * dt + 2f * k[o + 1]) * dt + k[o + 2];
        }
        curve -= s;
        if (curve >= DenseCurves || DenseFrames < 2)
            return 0f;
        // Dense: the slope of the sampled segment (central at an interior sample).
        var f = (time - DenseBegin) * DenseRate;
        var i = (int)MathF.Round(f);
        var i0 = Math.Clamp(i - 1, 0, DenseFrames - 1);
        var i1 = Math.Clamp(i + 1, 0, DenseFrames - 1);
        if (i1 == i0)
            return 0f;
        return (DenseSamples[i1 * DenseCurves + curve] - DenseSamples[i0 * DenseCurves + curve]) * DenseRate / (i1 - i0);
    }
}

public static partial class FigureClipParser
{
    /// <summary>
    /// Parses a non-legacy clip (docs/30 sections 5.3 to 5.5): the muscle-clip block's streamed, dense and constant value blocks, the value-array deltas and the generic bindings.
    /// Returns null for a legacy clip, or when the bytes do not fit the layout (a count out of range, a read past the end, or the clip not ending exactly where its last block does).
    /// </summary>
    public static MecanimClip? ParseNonLegacy(byte[] data)
    {
        try
        {
            var r = new Reader(data);
            var head = ParseLegacyPart(ref r, out var legacy);
            if (legacy)
                return null;
            r.Skip(24); // bounds
            r.U32(); // m_MuscleClipSize: not the serialized length (it runs 388 bytes over on every clip), so it is no oracle

            // HumanPose: root xform, look-at position and weight, goals, two hand poses, DoF, TDoF.
            r.Skip(40 + 12 + 16);
            r.Skip(64L * r.Count());
            for (var hand = 0; hand < 2; hand++)
            {
                r.Skip(40);
                r.Skip(4L * r.Count());
                r.Skip(16);
            }
            r.Skip(4L * r.Count());
            r.Skip(12L * r.Count());
            r.Skip(4 * 40 + 12); // start, stop and both foot-start xforms; average speed

            var words = r.Count();
            var streamed = new uint[words];
            for (var i = 0; i < words; i++)
                streamed[i] = r.U32();
            var streamedCurves = (int)r.U32();
            var denseFrames = r.I32();
            var denseCurves = (int)r.U32();
            var denseRate = r.F();
            var denseBegin = r.F();
            var denseCount = r.Count();
            var dense = new float[denseCount];
            for (var i = 0; i < denseCount; i++)
                dense[i] = r.F();
            var constCount = r.Count();
            var constants = new float[constCount];
            for (var i = 0; i < constCount; i++)
                constants[i] = r.F();
            var startTime = r.F();
            var stopTime = r.F();
            r.Skip(4 * 4); // orientation offset, level, cycle offset, average angular speed
            r.Skip(4L * r.Count()); // index array
            var deltaCount = r.Count();
            var delta = new (float, float)[deltaCount];
            for (var i = 0; i < deltaCount; i++)
                delta[i] = (r.F(), r.F());
            r.Skip(4L * r.Count()); // reference pose
            r.U8(); // mirror
            var loopTime = r.U8() != 0;
            r.U8(); // loop blend
            r.Skip(8);
            r.Align();

            var bindingCount = r.Count();
            var bindings = new List<MecanimBinding>(bindingCount);
            var cursor = 0;
            for (var i = 0; i < bindingCount; i++)
            {
                var path = r.U32();
                var attribute = r.U32();
                r.Skip(12);
                var typeId = r.I32();
                r.Skip(4); // customType, isPPtrCurve, padding
                var width = typeId == 4 ? (attribute == 2 ? 4 : 3) : 1;
                bindings.Add(new MecanimBinding(path, attribute, typeId, cursor, width));
                cursor += width;
            }

            r.Skip(12L * r.Count()); // pptr curve mapping
            r.Skip(2);
            r.Align();
            var eventCount = r.Count();
            for (var i = 0; i < eventCount; i++)
            {
                r.F();
                r.String();
                r.String();
                r.Skip(12);
                r.F();
                r.I32();
                r.I32();
            }
            if (r.Position != data.Length)
                return null;

            if (streamedCurves + denseCurves + constCount != deltaCount || denseCount != Math.Max(denseFrames, 0) * denseCurves)
                return null;

            // The streamed words: frames of (time, n, n keys of (curve, k0..k3)).
            var times = new List<float>[streamedCurves];
            var coefficients = new List<float>[streamedCurves];
            for (var i = 0; i < streamedCurves; i++)
            {
                times[i] = new List<float>();
                coefficients[i] = new List<float>();
            }
            var p = 0;
            while (p < words)
            {
                if (p + 2 > words)
                    return null;
                var t = BitConverter.Int32BitsToSingle((int)streamed[p]);
                var n = (int)streamed[p + 1];
                p += 2;
                if (n < 0 || p + 5L * n > words)
                    return null;
                for (var i = 0; i < n; i++)
                {
                    var curve = streamed[p];
                    if (curve >= streamedCurves)
                        return null;
                    times[curve].Add(t);
                    for (var j = 0; j < 4; j++)
                        coefficients[curve].Add(BitConverter.Int32BitsToSingle((int)streamed[p + 1 + j]));
                    p += 5;
                }
            }

            var timeArrays = new float[streamedCurves][];
            var coefficientArrays = new float[streamedCurves][];
            for (var i = 0; i < streamedCurves; i++)
            {
                timeArrays[i] = times[i].ToArray();
                coefficientArrays[i] = coefficients[i].ToArray();
            }
            return new MecanimClip(head.Name, startTime, stopTime, loopTime, head.SampleRate, bindings, timeArrays, coefficientArrays, denseCurves, denseFrames, denseRate, denseBegin, dense, constants, delta);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }
}
